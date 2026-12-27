using NOVORA.Service;
using NOVORA.NVIDIA;
using NOVORA.VisionEngine.Protocol;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace NOVORA.VisionEngine.Video;

/// <summary>
/// Decoder FFmpeg de VisionEngine. Block D conserva cada frame recibido con
/// av_frame_clone() para transferir ownership al renderer sin copiar los
/// planos de video en CPU.
/// </summary>
public sealed class VEVideoDecoder : IDisposable
{
    private static readonly ConcurrentDictionary<string, IntPtr> LoadedLibrariesVE =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly NLServiceNovoraPaths _paths;

    private IntPtr _avutilLibraryVE;
    private IntPtr _swresampleLibraryVE;
    private IntPtr _avcodecLibraryVE;

    private AvcodecFindDecoderByNameDelegate? _avcodecFindDecoderByNameVE;
    private AvcodecAllocContext3Delegate? _avcodecAllocContext3VE;
    private AvcodecOpen2Delegate? _avcodecOpen2VE;
    private AvcodecSendPacketDelegate? _avcodecSendPacketVE;
    private AvcodecReceiveFrameDelegate? _avcodecReceiveFrameVE;
    private AvcodecFreeContextDelegate? _avcodecFreeContextVE;
    private AvPacketAllocDelegate? _avPacketAllocVE;
    private AvPacketUnrefDelegate? _avPacketUnrefVE;
    private AvPacketFreeDelegate? _avPacketFreeVE;
    private AvPacketFromDataDelegate? _avPacketFromDataVE;
    private AvFrameAllocDelegate? _avFrameAllocVE;
    private AvFrameCloneDelegate? _avFrameCloneVE;
    private AvFrameUnrefDelegate? _avFrameUnrefVE;
    private AvFrameFreeDelegate? _avFrameFreeVE;
    private AvMallocDelegate? _avMallocVE;
    private AvFreeDelegate? _avFreeVE;
    private AvStrerrorDelegate? _avStrerrorVE;
    private AvOptSetDelegate? _avOptSetVE;
    private AvcodecGetHwConfigDelegate? _avcodecGetHwConfigVE;
    private AvHwdeviceFindTypeByNameDelegate? _avHwdeviceFindTypeByNameVE;
    private AvHwdeviceCtxCreateDelegate? _avHwdeviceCtxCreateVE;
    private AvHwframeTransferDataDelegate? _avHwframeTransferDataVE;
    private AvFrameCopyPropsDelegate? _avFrameCopyPropsVE;
    private AvBufferRefDelegate? _avBufferRefVE;
    private AvBufferUnrefDelegate? _avBufferUnrefVE;
    private AvGetPixFmtDelegate? _avGetPixFmtVE;
    private IntPtr _avcodecDefaultGetFormatExportVE;

    // Offsets ABI verificados en FFmpeg 8 (avcodec-62.dll / avutil-60.dll, Windows x64)
    // y validados en tiempo de ejecución contra avcodec_default_get_format antes de escribir.
    private const int AvCodecContextGetFormatOffsetVE = 0xC0;
    private const int AvCodecContextHwDeviceCtxOffsetVE = 0x230;
    private const int AvCodecHwConfigPixFmtOffsetVE = 0;
    private const int AvCodecHwConfigMethodsOffsetVE = 4;
    private const int AvCodecHwConfigDeviceTypeOffsetVE = 8;
    private const int AvCodecHwConfigMethodHwDeviceCtxVE = 0x01;
    private const int AvFrameFormatOffsetVE = 116;

    private IntPtr _codecContextVE;
    private IntPtr _hwDeviceCtxVE;
    private IntPtr _packetVE;
    private IntPtr _frameVE;
    private IntPtr _swFrameVE;

    private AvCodecGetFormatDelegate? _getFormatCallbackVE;
    private GCHandle _getFormatHandleVE;
    private int _d3d11PixFmtVE = VEVideoPixelFormatSelector.AvPixFmtNone;
    private bool _isD3D11VaVE;

    private VEProtocolCodec? _codecVE;
    private long _frameSequenceVE;
    private long _backendFramesVE;
    // FFmpeg exige ceros al final de cada bitstream. Reutilizar este bloque
    // inmutable evita una asignación administrada por paquete de video.
    private static readonly byte[] FfmpegInputPaddingVE =
        new byte[VEProtocolConstants.FfmpegInputPaddingSizeVE];
    private byte[]? _configurationVE;
    private bool _lowLatencyRequestedVE;
    private bool _disposed;

    public VEVideoDecoder(NLServiceNovoraPaths paths)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
    }

    public bool IsInitializedVE
        => _codecContextVE != IntPtr.Zero;

    public VEProtocolCodec? CodecVE
        => _codecVE;

    public string DecoderNameVE { get; private set; } = "Sin decoder";
    public string? FallbackReasonVE { get; private set; }
    public bool IsD3D11VaVE => _isD3D11VaVE;
    public bool IsNvidiaVE => DecoderNameVE.EndsWith("_cuvid", StringComparison.Ordinal);
    public bool IsHardwareDecoderVE => _isD3D11VaVE || IsNvidiaVE;
    public bool IsD3D11VaActiveVE => _isD3D11VaVE && _backendFramesVE > 0;
    public bool NvdecActiveVE => IsNvidiaVE && _backendFramesVE > 0;
    public bool IsHardwareActiveVE => (_isD3D11VaVE || IsNvidiaVE) && _backendFramesVE > 0;
    public long BackendFramesDecodedVE => _backendFramesVE;
    public bool LowDelayEnabledVE { get; private set; }

    public void InitializeVE(VEProtocolCodec codec, bool preferNvidia = false)
        => InitializeVE(codec, new VEAccelerationRequest(preferNvidia
            ? VEAccelerationBackend.NvidiaNvdec : VEAccelerationBackend.Software), lowLatency: false);

    public void InitializeVE(VEProtocolCodec codec, VEAccelerationRequest acceleration, bool lowLatency)
    {
        ThrowIfDisposedVE();
        ArgumentNullException.ThrowIfNull(acceleration);
        if (!Enum.IsDefined(acceleration.Backend)) throw new ArgumentOutOfRangeException(nameof(acceleration));

        if (IsInitializedVE)
        {
            if (_codecVE == codec)
            {
                return;
            }

            throw new InvalidOperationException(
                "VEVideoDecoder ya fue inicializado con otro codec.");
        }

        if (!codec.IsVideoVE())
        {
            throw new NotSupportedException(
                $"Codec VisionEngine no soportado: {codec}.");
        }

        ValidateLibrariesVE();
        LoadLibrariesVE();
        LoadExportsVE();

        _lowLatencyRequestedVE = lowLatency;
        FallbackReasonVE = null;

        try
        {
            switch (acceleration.Backend)
            {
                case VEAccelerationBackend.Automatic:
                case VEAccelerationBackend.D3D11VA:
                    try
                    {
                        OpenD3D11VaDecoderVE(codec);
                    }
                    catch (Exception ex) when (ex is VEVideoFfmpegException or NotSupportedException or EntryPointNotFoundException)
                    {
                        FallbackReasonVE = ex.Message;
                        OpenDecoderVE(codec.GetFfmpegDecoderNameVE());
                    }
                    break;

                case VEAccelerationBackend.NvidiaNvdec:
                    string? cuvidName = NLNVIDIADecoder.GetNameVE(codec);
                    if (cuvidName is not null)
                    {
                        try
                        {
                            OpenDecoderVE(cuvidName);
                        }
                        catch (Exception ex) when (ex is VEVideoFfmpegException or NotSupportedException)
                        {
                            FallbackReasonVE = ex.Message;
                            OpenDecoderVE(codec.GetFfmpegDecoderNameVE());
                        }
                    }
                    else
                    {
                        FallbackReasonVE = $"CUVID no soporta {codec}; se usa software.";
                        OpenDecoderVE(codec.GetFfmpegDecoderNameVE());
                    }
                    break;

                case VEAccelerationBackend.Intel:
                case VEAccelerationBackend.Amd:
                    FallbackReasonVE = $"El decoder VisionEngine no implementa {acceleration.Backend}; se usa software.";
                    OpenDecoderVE(codec.GetFfmpegDecoderNameVE());
                    break;

                default:
                    OpenDecoderVE(codec.GetFfmpegDecoderNameVE());
                    break;
            }

            _packetVE = _avPacketAllocVE!();
            _frameVE = _avFrameAllocVE!();
            _swFrameVE = _avFrameAllocVE!();

            if (_packetVE == IntPtr.Zero ||
                _frameVE == IntPtr.Zero ||
                _swFrameVE == IntPtr.Zero)
            {
                throw new OutOfMemoryException(
                    "FFmpeg no pudo reservar AVPacket/AVFrame para VisionEngine.");
            }

            _codecVE = codec;
        }
        catch
        {
            if (_packetVE != IntPtr.Zero && _avPacketFreeVE is not null)
                _avPacketFreeVE(ref _packetVE);
            if (_frameVE != IntPtr.Zero && _avFrameFreeVE is not null)
                _avFrameFreeVE(ref _frameVE);
            if (_swFrameVE != IntPtr.Zero && _avFrameFreeVE is not null)
                _avFrameFreeVE(ref _swFrameVE);
            ReleaseContextAndHwStateVE();
            throw;
        }
    }

    private void OpenD3D11VaDecoderVE(VEProtocolCodec codec)
    {
        if (IntPtr.Size != 8)
            throw new NotSupportedException("D3D11VA en VisionEngine requiere proceso Windows x64.");

        if (_avcodecGetHwConfigVE is null ||
            _avcodecDefaultGetFormatExportVE == IntPtr.Zero ||
            _avHwdeviceFindTypeByNameVE is null ||
            _avHwdeviceCtxCreateVE is null ||
            _avHwframeTransferDataVE is null ||
            _avFrameCopyPropsVE is null ||
            _avBufferRefVE is null ||
            _avBufferUnrefVE is null)
        {
            throw new NotSupportedException("FFmpeg cargado no expone los símbolos D3D11VA requeridos.");
        }

        int deviceType = _avHwdeviceFindTypeByNameVE("d3d11va");
        if (deviceType <= 0)
            throw new NotSupportedException("FFmpeg no soporta el dispositivo hardware d3d11va.");

        string baseName = codec.GetFfmpegDecoderNameVE();
        IntPtr codecPointer = _avcodecFindDecoderByNameVE!(baseName);
        if (codecPointer == IntPtr.Zero)
            throw new NotSupportedException($"FFmpeg no contiene decoder '{baseName}'.");

        int hwPixFmt = ProbeD3D11VaPixelFormatVE(codecPointer, deviceType);
        if (hwPixFmt == VEVideoPixelFormatSelector.AvPixFmtNone)
            throw new NotSupportedException($"El decoder FFmpeg '{baseName}' no expone configuración D3D11VA.");

        ReleaseContextAndHwStateVE();

        IntPtr hwDeviceCtx = IntPtr.Zero;
        try
        {
            int deviceResult = _avHwdeviceCtxCreateVE(
                out hwDeviceCtx,
                deviceType,
                IntPtr.Zero,
                IntPtr.Zero,
                0);
            if (deviceResult < 0 || hwDeviceCtx == IntPtr.Zero)
                throw CreateVEVideoFfmpegException("av_hwdevice_ctx_create (d3d11va)", deviceResult);

            _hwDeviceCtxVE = hwDeviceCtx;
            hwDeviceCtx = IntPtr.Zero;

            _codecContextVE = _avcodecAllocContext3VE!(codecPointer);
            if (_codecContextVE == IntPtr.Zero)
                throw new OutOfMemoryException("No se pudo crear AVCodecContext para D3D11VA.");

            // Verificación ABI en tiempo de ejecución: confirma que avcodec-62.dll conserva
            // get_format en 0xC0 y hw_device_ctx vacío en 0x230 antes de escribir campos.
            IntPtr observedGetFormat = Marshal.ReadIntPtr(_codecContextVE, AvCodecContextGetFormatOffsetVE);
            IntPtr observedHwDevice = Marshal.ReadIntPtr(_codecContextVE, AvCodecContextHwDeviceCtxOffsetVE);
            if (observedGetFormat != _avcodecDefaultGetFormatExportVE || observedHwDevice != IntPtr.Zero)
                throw new NotSupportedException("ABI de AVCodecContext incompatible con D3D11VA; se usa software.");

            IntPtr contextDeviceRef = _avBufferRefVE(_hwDeviceCtxVE);
            if (contextDeviceRef == IntPtr.Zero)
                throw new OutOfMemoryException("FFmpeg no pudo referenciar hw_device_ctx para D3D11VA.");

            Marshal.WriteIntPtr(_codecContextVE, AvCodecContextHwDeviceCtxOffsetVE, contextDeviceRef);

            _d3d11PixFmtVE = hwPixFmt;
            _getFormatCallbackVE = SelectD3D11VaPixelFormatVE;
            _getFormatHandleVE = GCHandle.Alloc(_getFormatCallbackVE);
            IntPtr callbackPtr = Marshal.GetFunctionPointerForDelegate(_getFormatCallbackVE);
            Marshal.WriteIntPtr(_codecContextVE, AvCodecContextGetFormatOffsetVE, callbackPtr);

            LowDelayEnabledVE = false;
            if (_lowLatencyRequestedVE)
            {
                int optionResult = _avOptSetVE!(_codecContextVE, "flags", "+low_delay", 0);
                if (optionResult < 0)
                    throw CreateVEVideoFfmpegException("av_opt_set low_delay", optionResult);
                LowDelayEnabledVE = true;
            }

            int openResult = _avcodecOpen2VE!(_codecContextVE, codecPointer, IntPtr.Zero);
            if (openResult < 0)
                throw CreateVEVideoFfmpegException($"avcodec_open2 ({baseName}_d3d11va)", openResult);

            _isD3D11VaVE = true;
            DecoderNameVE = $"{baseName}_d3d11va";
            _backendFramesVE = 0;
        }
        catch
        {
            if (hwDeviceCtx != IntPtr.Zero)
                _avBufferUnrefVE(ref hwDeviceCtx);
            ReleaseContextAndHwStateVE();
            throw;
        }
    }

    private int ProbeD3D11VaPixelFormatVE(IntPtr codecPointer, int d3d11DeviceType)
    {
        int expectedD3D11PixFmt = _avGetPixFmtVE is not null
            ? _avGetPixFmtVE("d3d11")
            : VEVideoPixelFormatSelector.AvPixFmtD3D11;

        for (int index = 0; ; index++)
        {
            IntPtr config = _avcodecGetHwConfigVE!(codecPointer, index);
            if (config == IntPtr.Zero)
                return VEVideoPixelFormatSelector.AvPixFmtNone;

            int methods = Marshal.ReadInt32(config, AvCodecHwConfigMethodsOffsetVE);
            if ((methods & AvCodecHwConfigMethodHwDeviceCtxVE) == 0)
                continue;

            int deviceType = Marshal.ReadInt32(config, AvCodecHwConfigDeviceTypeOffsetVE);
            if (deviceType != d3d11DeviceType)
                continue;

            int pixFmt = Marshal.ReadInt32(config, AvCodecHwConfigPixFmtOffsetVE);
            if (expectedD3D11PixFmt >= 0 && pixFmt != expectedD3D11PixFmt)
                continue;

            return pixFmt;
        }
    }

    private int SelectD3D11VaPixelFormatVE(IntPtr codecContext, IntPtr pixFmts)
    {
        try
        {
            if (pixFmts == IntPtr.Zero)
                return VEVideoPixelFormatSelector.AvPixFmtNone;

            Span<int> offered = stackalloc int[64];
            int count = 0;
            while (count < offered.Length)
            {
                int fmt = Marshal.ReadInt32(pixFmts, count * sizeof(int));
                if (fmt == VEVideoPixelFormatSelector.AvPixFmtNone)
                    break;
                offered[count++] = fmt;
            }

            return VEVideoPixelFormatSelector.SelectFormatVE(
                offered[..count],
                preferredHardwareFormat: _d3d11PixFmtVE,
                allowHardware: true);
        }
        catch
        {
            return VEVideoPixelFormatSelector.AvPixFmtNone;
        }
    }

    private void ReleaseContextAndHwStateVE()
    {
        if (_codecContextVE != IntPtr.Zero && _avcodecFreeContextVE is not null)
            _avcodecFreeContextVE(ref _codecContextVE);

        if (_hwDeviceCtxVE != IntPtr.Zero && _avBufferUnrefVE is not null)
            _avBufferUnrefVE(ref _hwDeviceCtxVE);

        if (_getFormatHandleVE.IsAllocated)
            _getFormatHandleVE.Free();

        _getFormatCallbackVE = null;
        _d3d11PixFmtVE = VEVideoPixelFormatSelector.AvPixFmtNone;
        _isD3D11VaVE = false;
    }

    private void OpenDecoderVE(string name)
    {
        ReleaseContextAndHwStateVE();
        IntPtr codecPointer = _avcodecFindDecoderByNameVE!(name);
        if (codecPointer == IntPtr.Zero)
            throw new NotSupportedException($"FFmpeg no contiene decoder '{name}'.");
        _codecContextVE = _avcodecAllocContext3VE!(codecPointer);
        if (_codecContextVE == IntPtr.Zero) throw new OutOfMemoryException("No se pudo crear AVCodecContext.");
        LowDelayEnabledVE = false;
        if (_lowLatencyRequestedVE || name.EndsWith("_cuvid", StringComparison.Ordinal))
        {
            // FFmpeg CUVID usa ulMaxDisplayDelay=0 con low_delay; sin offsets de AVCodecContext.
            int optionResult = _avOptSetVE!(_codecContextVE, "flags", "+low_delay", 0);
            if (optionResult < 0)
            {
                _avcodecFreeContextVE!(ref _codecContextVE);
                throw CreateVEVideoFfmpegException("av_opt_set low_delay", optionResult);
            }
            LowDelayEnabledVE = true;
        }
        int result = _avcodecOpen2VE!(_codecContextVE, codecPointer, IntPtr.Zero);
        if (result < 0)
        {
            _avcodecFreeContextVE!(ref _codecContextVE);
            throw CreateVEVideoFfmpegException($"avcodec_open2 ({name})", result);
        }
        DecoderNameVE = name;
        _backendFramesVE = 0;
    }

    public void ConfigureVE(byte[] configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ConfigureVE(configuration.AsSpan());
    }

    public void ConfigureVE(ReadOnlySpan<byte> configuration)
    {
        ThrowIfDisposedVE();
        if (_configurationVE is not null && configuration.SequenceEqual(_configurationVE)) return;
        _configurationVE = configuration.ToArray();
        if (!IsNvidiaVE || _backendFramesVE == 0) return;
        // CUVID no puede ampliar un pool existente al rotar/cambiar el tamaño.
        // Cada nueva configuración abre un contexto, conservando los clones en CPU.
        try { OpenDecoderVE(DecoderNameVE); }
        catch (Exception ex) when (ex is VEVideoFfmpegException or NotSupportedException)
        {
            FallBackToSoftwareVE(ex);
        }
    }

    // Conserva cargada libavutil: el renderer puede poseer clones del decoder anterior.
    public void FallBackToSoftwareVE(Exception reason)
    {
        ThrowIfDisposedVE();
        ArgumentNullException.ThrowIfNull(reason);
        if (!IsHardwareDecoderVE || _codecVE is not VEProtocolCodec codec)
            throw new InvalidOperationException("No hay decoder hardware que sustituir.");
        FallbackReasonVE = reason.Message;
        if (_swFrameVE != IntPtr.Zero) _avFrameUnrefVE!(_swFrameVE);
        _avFrameUnrefVE!(_frameVE);
        OpenDecoderVE(codec.GetFfmpegDecoderNameVE());
    }

    public sealed class VEVideoFfmpegException(string message) : InvalidOperationException(message);

    public IReadOnlyList<VEVideoFrame> DecodeVE(
        VEVideoPacket packet,
        VEProtocolSession session)
    {
        ThrowIfDisposedVE();
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(session);

        if (!IsInitializedVE ||
            _codecVE is not VEProtocolCodec codec)
        {
            throw new InvalidOperationException(
                "VEVideoDecoder no está inicializado.");
        }

        if (packet.IsConfiguration)
        {
            return Array.Empty<VEVideoFrame>();
        }

        session.ValidateVE();
        int packetLength = packet.LengthVE;

        IntPtr inputBuffer =
            _avMallocVE!(
                checked((nuint)(
                    packetLength +
                    VEProtocolConstants.FfmpegInputPaddingSizeVE)));

        if (inputBuffer == IntPtr.Zero)
        {
            throw new OutOfMemoryException(
                "FFmpeg no pudo reservar el bitstream de VisionEngine.");
        }

        bool packetOwnsBuffer = false;
        List<VEVideoFrame> frames = [];

        try
        {
            Marshal.Copy(
                packet.Data,
                0,
                inputBuffer,
                packetLength);

            Marshal.Copy(
                FfmpegInputPaddingVE,
                0,
                IntPtr.Add(inputBuffer, packetLength),
                FfmpegInputPaddingVE.Length);

            int packetResult =
                _avPacketFromDataVE!(
                    _packetVE,
                    inputBuffer,
                    packetLength);

            if (packetResult < 0)
            {
                throw CreateVEVideoFfmpegException(
                    "av_packet_from_data",
                    packetResult);
            }

            packetOwnsBuffer = true;

            int sendResult =
                _avcodecSendPacketVE!(
                    _codecContextVE,
                    _packetVE);

            if (sendResult == VEProtocolConstants.FfmpegAgainVE)
            {
                DrainFramesVE(frames, packet.PresentationTimeUs, codec, session, packet.ReceivedTimestamp);
                sendResult = _avcodecSendPacketVE!(_codecContextVE, _packetVE);
            }
            if (sendResult < 0) throw CreateVEVideoFfmpegException("avcodec_send_packet", sendResult);

            DrainFramesVE(
                frames,
                packet.PresentationTimeUs,
                codec,
                session,
                packet.ReceivedTimestamp);

            return frames;
        }
        catch
        {
            foreach (VEVideoFrame frame in frames) frame.Dispose();
            throw;
        }
        finally
        {
            if (packetOwnsBuffer)
            {
                _avPacketUnrefVE!(_packetVE);
            }
            else if (inputBuffer != IntPtr.Zero)
            {
                _avFreeVE!(inputBuffer);
            }
        }
    }

    private void DrainFramesVE(
        List<VEVideoFrame> frames,
        long? sourcePts,
        VEProtocolCodec codec,
        VEProtocolSession session,
        long receivedTimestamp)
    {
        while (true)
        {
            int receiveResult =
                _avcodecReceiveFrameVE!(
                    _codecContextVE,
                    _frameVE);

            if (receiveResult == VEProtocolConstants.FfmpegAgainVE ||
                receiveResult == VEProtocolConstants.FfmpegEofVE)
            {
                return;
            }

            if (receiveResult < 0)
            {
                throw CreateVEVideoFfmpegException(
                    "avcodec_receive_frame",
                    receiveResult);
            }

            IntPtr clonedFrame = IntPtr.Zero;

            try
            {
                IntPtr sourceCpuFrame = _frameVE;

                if (_isD3D11VaVE)
                {
                    int rawFormat = Marshal.ReadInt32(_frameVE, AvFrameFormatOffsetVE);
                    if (rawFormat == _d3d11PixFmtVE)
                    {
                        // Transferencia explícita GPU (D3D11VA) -> CPU (NV12); NO es zero-copy.
                        _avFrameUnrefVE!(_swFrameVE);
                        int transferResult = _avHwframeTransferDataVE!(_swFrameVE, _frameVE, 0);
                        if (transferResult < 0)
                        {
                            throw CreateVEVideoFfmpegException(
                                "av_hwframe_transfer_data (d3d11va->cpu)",
                                transferResult);
                        }

                        // Preserva pts, best_effort_timestamp y propiedades del frame en CPU.
                        int propsResult = _avFrameCopyPropsVE!(_swFrameVE, _frameVE);
                        if (propsResult < 0)
                        {
                            throw CreateVEVideoFfmpegException(
                                "av_frame_copy_props (d3d11va->cpu)",
                                propsResult);
                        }

                        sourceCpuFrame = _swFrameVE;
                    }
                    else
                    {
                        // get_format eligió un formato CPU porque el perfil/stream no pudo usar D3D11VA.
                        // Nunca reportar D3D11VA como activo cuando los frames se decodifican en software.
                        _isD3D11VaVE = false;
                        DecoderNameVE = codec.GetFfmpegDecoderNameVE();
                        FallbackReasonVE ??= "D3D11VA no ofreció formato hardware para este stream; se usa software.";
                        _backendFramesVE = 0;
                    }
                }

                VEVideoLayout layout =
                    VEVideoNativeFrame.ReadVE(sourceCpuFrame);

                if (!VEVideoPixelFormatSelector.IsSupportedCpuPixelFormatVE(layout.NativePixelFormat))
                {
                    throw new VEVideoFfmpegException(
                        $"Formato de píxel CPU no soportado ({layout.NativePixelFormat}) para VisionEngine; se requiere 8-bit (YUV420P/NV12/NV21).");
                }

                long sequence =
                    Interlocked.Increment(
                        ref _frameSequenceVE);

                clonedFrame =
                    _avFrameCloneVE!(sourceCpuFrame);

                if (clonedFrame == IntPtr.Zero)
                {
                    throw new OutOfMemoryException(
                        "FFmpeg no pudo clonar AVFrame para RendererVE.");
                }

                frames.Add(
                    new VEVideoFrame(
                        sequence: sequence,
                        sourcePresentationTimeUs: sourcePts,
                        codec: codec,
                        expectedWidth: session.Width,
                        expectedHeight: session.Height,
                        decodedAtUtc: DateTimeOffset.UtcNow,
                        nativeFrame: clonedFrame,
                        layout: layout,
                        release: ReleaseClonedFrameVE,
                        receivedTimestamp: receivedTimestamp));

                _backendFramesVE++;
                clonedFrame = IntPtr.Zero;
            }
            finally
            {
                if (clonedFrame != IntPtr.Zero)
                    ReleaseClonedFrameVE(clonedFrame);

                if (_swFrameVE != IntPtr.Zero)
                    _avFrameUnrefVE!(_swFrameVE);

                _avFrameUnrefVE!(_frameVE);
            }
        }
    }

    private void ValidateLibrariesVE()
    {
        string avcodec = Path.Combine(
            _paths.ToolsDirectory,
            "avcodec-62.dll");

        string avutil = Path.Combine(
            _paths.ToolsDirectory,
            "avutil-60.dll");

        string swresample = Path.Combine(
            _paths.ToolsDirectory,
            "swresample-6.dll");

        if (!File.Exists(avcodec))
        {
            throw new FileNotFoundException(
                "VisionEngine no encuentra FFmpeg avcodec-62.dll.",
                avcodec);
        }

        if (!File.Exists(avutil))
        {
            throw new FileNotFoundException(
                "VisionEngine no encuentra FFmpeg avutil-60.dll.",
                avutil);
        }

        if (!File.Exists(swresample))
        {
            throw new FileNotFoundException(
                "VisionEngine no encuentra FFmpeg swresample-6.dll.",
                swresample);
        }
    }

    private void LoadLibrariesVE()
    {
        string avutil = Path.Combine(
            _paths.ToolsDirectory,
            "avutil-60.dll");

        string swresample = Path.Combine(
            _paths.ToolsDirectory,
            "swresample-6.dll");

        string avcodec = Path.Combine(
            _paths.ToolsDirectory,
            "avcodec-62.dll");

        // El avcodec compartido depende de avutil y swresample. Los cargamos una
        // sola vez por proceso (sin NativeLibrary.Free al cerrar la sesión) para
        // evitar use-after-free si un VEVideoFrame clonado se libera durante una
        // suspensión con preserveRendererVE: true.
        _avutilLibraryVE = LoadedLibrariesVE.GetOrAdd(avutil, static path => NativeLibrary.Load(path));
        _swresampleLibraryVE = LoadedLibrariesVE.GetOrAdd(swresample, static path => NativeLibrary.Load(path));
        _avcodecLibraryVE = LoadedLibrariesVE.GetOrAdd(avcodec, static path => NativeLibrary.Load(path));
    }

    private void LoadExportsVE()
    {
        _avOptSetVE = LoadDelegateVE<AvOptSetDelegate>(_avutilLibraryVE, "av_opt_set");
        _avcodecFindDecoderByNameVE = LoadDelegateVE<AvcodecFindDecoderByNameDelegate>(
            _avcodecLibraryVE,
            "avcodec_find_decoder_by_name");

        _avcodecAllocContext3VE = LoadDelegateVE<AvcodecAllocContext3Delegate>(
            _avcodecLibraryVE,
            "avcodec_alloc_context3");

        _avcodecOpen2VE = LoadDelegateVE<AvcodecOpen2Delegate>(
            _avcodecLibraryVE,
            "avcodec_open2");

        _avcodecSendPacketVE = LoadDelegateVE<AvcodecSendPacketDelegate>(
            _avcodecLibraryVE,
            "avcodec_send_packet");

        _avcodecReceiveFrameVE = LoadDelegateVE<AvcodecReceiveFrameDelegate>(
            _avcodecLibraryVE,
            "avcodec_receive_frame");

        _avcodecFreeContextVE = LoadDelegateVE<AvcodecFreeContextDelegate>(
            _avcodecLibraryVE,
            "avcodec_free_context");

        _avPacketAllocVE = LoadDelegateVE<AvPacketAllocDelegate>(
            _avcodecLibraryVE,
            "av_packet_alloc");

        _avPacketUnrefVE = LoadDelegateVE<AvPacketUnrefDelegate>(
            _avcodecLibraryVE,
            "av_packet_unref");

        _avPacketFreeVE = LoadDelegateVE<AvPacketFreeDelegate>(
            _avcodecLibraryVE,
            "av_packet_free");

        _avPacketFromDataVE = LoadDelegateVE<AvPacketFromDataDelegate>(
            _avcodecLibraryVE,
            "av_packet_from_data");

        _avFrameAllocVE = LoadDelegateVE<AvFrameAllocDelegate>(
            _avutilLibraryVE,
            "av_frame_alloc");

        _avFrameCloneVE = LoadDelegateVE<AvFrameCloneDelegate>(
            _avutilLibraryVE,
            "av_frame_clone");

        _avFrameUnrefVE = LoadDelegateVE<AvFrameUnrefDelegate>(
            _avutilLibraryVE,
            "av_frame_unref");

        _avFrameFreeVE = LoadDelegateVE<AvFrameFreeDelegate>(
            _avutilLibraryVE,
            "av_frame_free");

        _avMallocVE = LoadDelegateVE<AvMallocDelegate>(
            _avutilLibraryVE,
            "av_malloc");

        _avFreeVE = LoadDelegateVE<AvFreeDelegate>(
            _avutilLibraryVE,
            "av_free");

        _avStrerrorVE = LoadDelegateVE<AvStrerrorDelegate>(
            _avutilLibraryVE,
            "av_strerror");

        _avcodecGetHwConfigVE = TryLoadDelegateVE<AvcodecGetHwConfigDelegate>(
            _avcodecLibraryVE,
            "avcodec_get_hw_config");

        _avcodecDefaultGetFormatExportVE = NativeLibrary.TryGetExport(
            _avcodecLibraryVE,
            "avcodec_default_get_format",
            out IntPtr defaultGetFormat)
            ? defaultGetFormat
            : IntPtr.Zero;

        _avHwdeviceFindTypeByNameVE = TryLoadDelegateVE<AvHwdeviceFindTypeByNameDelegate>(
            _avutilLibraryVE,
            "av_hwdevice_find_type_by_name");

        _avHwdeviceCtxCreateVE = TryLoadDelegateVE<AvHwdeviceCtxCreateDelegate>(
            _avutilLibraryVE,
            "av_hwdevice_ctx_create");

        _avHwframeTransferDataVE = TryLoadDelegateVE<AvHwframeTransferDataDelegate>(
            _avutilLibraryVE,
            "av_hwframe_transfer_data");

        _avFrameCopyPropsVE = TryLoadDelegateVE<AvFrameCopyPropsDelegate>(
            _avutilLibraryVE,
            "av_frame_copy_props");

        _avBufferRefVE = TryLoadDelegateVE<AvBufferRefDelegate>(
            _avutilLibraryVE,
            "av_buffer_ref");

        _avBufferUnrefVE = TryLoadDelegateVE<AvBufferUnrefDelegate>(
            _avutilLibraryVE,
            "av_buffer_unref");

        _avGetPixFmtVE = TryLoadDelegateVE<AvGetPixFmtDelegate>(
            _avutilLibraryVE,
            "av_get_pix_fmt");
    }

    private static TDelegate? TryLoadDelegateVE<TDelegate>(
        IntPtr library,
        string exportName)
        where TDelegate : Delegate
    {
        if (!NativeLibrary.TryGetExport(library, exportName, out IntPtr export))
            return null;

        return Marshal.GetDelegateForFunctionPointer<TDelegate>(export);
    }

    private static TDelegate LoadDelegateVE<TDelegate>(
        IntPtr library,
        string exportName)
        where TDelegate : Delegate
    {
        IntPtr export =
            NativeLibrary.GetExport(
                library,
                exportName);

        return Marshal.GetDelegateForFunctionPointer<TDelegate>(
            export);
    }

    private Exception CreateVEVideoFfmpegException(
        string operation,
        int errorCode)
    {
        string detail = GetFfmpegErrorVE(errorCode);

        return new VEVideoFfmpegException(
            $"FFmpeg {operation} falló ({errorCode}): {detail}");
    }

    private string GetFfmpegErrorVE(int errorCode)
    {
        if (_avStrerrorVE is null)
        {
            return "error desconocido";
        }

        const int bufferSize = 256;
        IntPtr buffer =
            Marshal.AllocHGlobal(bufferSize);

        try
        {
            int result =
                _avStrerrorVE(
                    errorCode,
                    buffer,
                    bufferSize);

            if (result < 0)
            {
                return "error desconocido";
            }

            return Marshal.PtrToStringAnsi(buffer)
                ?? "error desconocido";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }


    private void ReleaseClonedFrameVE(IntPtr frame)
    {
        if (frame == IntPtr.Zero)
            return;

        AvFrameFreeDelegate free = _avFrameFreeVE
            ?? throw new ObjectDisposedException(
                nameof(VEVideoDecoder),
                "libavutil ya fue liberado antes que un VEVideoFrame.");

        IntPtr local = frame;
        free(ref local);
    }

    private void ThrowIfDisposedVE()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_packetVE != IntPtr.Zero &&
            _avPacketFreeVE is not null)
        {
            _avPacketFreeVE(ref _packetVE);
        }

        if (_frameVE != IntPtr.Zero &&
            _avFrameFreeVE is not null)
        {
            _avFrameFreeVE(ref _frameVE);
        }

        if (_swFrameVE != IntPtr.Zero &&
            _avFrameFreeVE is not null)
        {
            _avFrameFreeVE(ref _swFrameVE);
        }

        ReleaseContextAndHwStateVE();

        // Las DLLs nativas de FFmpeg permanecen cargadas durante la vida del
        // proceso para que cualquier VEVideoFrame aún en vuelo pueda invocar
        // av_frame_free de forma segura sin 0xC0000005.
        _avcodecLibraryVE = IntPtr.Zero;
        _swresampleLibraryVE = IntPtr.Zero;
        _avutilLibraryVE = IntPtr.Zero;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvOptSetDelegate(IntPtr target,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int searchFlags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AvcodecFindDecoderByNameDelegate(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AvcodecAllocContext3Delegate(IntPtr codec);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvcodecOpen2Delegate(
        IntPtr codecContext,
        IntPtr codec,
        IntPtr options);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvcodecSendPacketDelegate(
        IntPtr codecContext,
        IntPtr packet);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvcodecReceiveFrameDelegate(
        IntPtr codecContext,
        IntPtr frame);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void AvcodecFreeContextDelegate(
        ref IntPtr codecContext);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AvPacketAllocDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void AvPacketUnrefDelegate(IntPtr packet);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void AvPacketFreeDelegate(ref IntPtr packet);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvPacketFromDataDelegate(
        IntPtr packet,
        IntPtr data,
        int size);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AvFrameAllocDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AvFrameCloneDelegate(IntPtr source);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void AvFrameUnrefDelegate(IntPtr frame);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void AvFrameFreeDelegate(ref IntPtr frame);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AvMallocDelegate(nuint size);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void AvFreeDelegate(IntPtr pointer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvStrerrorDelegate(
        int errorCode,
        IntPtr errorBuffer,
        nuint errorBufferSize);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AvcodecGetHwConfigDelegate(
        IntPtr codec,
        int index);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvCodecGetFormatDelegate(
        IntPtr codecContext,
        IntPtr pixFmts);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvHwdeviceFindTypeByNameDelegate(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvHwdeviceCtxCreateDelegate(
        out IntPtr deviceCtx,
        int type,
        IntPtr device,
        IntPtr options,
        int flags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvHwframeTransferDataDelegate(
        IntPtr dst,
        IntPtr src,
        int flags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvFrameCopyPropsDelegate(
        IntPtr dst,
        IntPtr src);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AvBufferRefDelegate(IntPtr buffer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void AvBufferUnrefDelegate(ref IntPtr buffer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AvGetPixFmtDelegate(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
}
