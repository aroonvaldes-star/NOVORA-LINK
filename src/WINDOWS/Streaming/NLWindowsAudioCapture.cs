using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using NOVORA.VisionEngine.Audio;

namespace NOVORA.Streaming;

/// <summary>
/// Captura y enumeración nativa de audio en Windows mediante Core Audio (WASAPI)
/// para alimentación directa de PCM16LE 48 kHz estéreo a <see cref="NLStreamingService"/>
/// sin depender de Stereo Mix ni cables virtuales DirectShow.
/// </summary>
internal static class NLWindowsAudioCapture
{
    public const int TargetSampleRate = 48000;
    public const int TargetChannels = 2;

    private const uint DeviceStateActive = 0x00000001;
    private const uint ClsCtxAll = 0x17;
    private const uint StgmRead = 0x00000000;
    private const int AudioClientShareModeShared = 0;
    private const uint AudclntStreamFlagsLoopback = 0x00020000;
    private const uint AudclntBufferFlagsSilent = 0x00000002;
    private const int AudclntEDeviceInvalidated = unchecked((int)0x88890004);
    private const ushort VtLpwstr = 31;
    private const ushort WaveFormatPcm = 1;
    private const ushort WaveFormatIeeeFloat = 3;
    private const ushort WaveFormatExtensible = 0xFFFE;

    private static readonly Guid ClsidMmDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidIAudioClient = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
    private static readonly Guid IidIAudioCaptureClient = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
    private static readonly Guid KsDataFormatSubtypePcm = new("00000001-0000-0010-8000-00AA00389B71");
    private static readonly Guid KsDataFormatSubtypeIeeeFloat = new("00000003-0000-0010-8000-00AA00389B71");

    private static readonly PropertyKey PkeyDeviceFriendlyName = new()
    {
        Fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        Pid = 14
    };

    /// <summary>
    /// Enumera fuentes de audio disponibles en Windows:
    /// - Automático (VisionEngine / Sistema)
    /// - Audio interno de VisionEngine (teléfono Android)
    /// - Salidas WASAPI Loopback (predeterminada y endpoints activos)
    /// - Micrófonos WASAPI Capture (predeterminado y endpoints activos)
    /// </summary>
    public static IReadOnlyList<NLStreamAudioSourceOption> DiscoverAudioSources(bool visionAudioActive = false)
    {
        var list = new List<NLStreamAudioSourceOption>
        {
            new(
                "",
                "Automático (Teléfono en VisionEngine / Audio del PC)",
                "Selección inteligente de audio",
                IsMonitor: true,
                IsRunning: true,
                IsDefaultSinkMonitor: true),
            new(
                NLStreamingService.VisionEngineAudioDevice,
                visionAudioActive
                    ? "Audio del teléfono (VisionEngine · Activo)"
                    : "Audio del teléfono (VisionEngine)",
                "Audio interno directo desde VisionEngine",
                IsMonitor: true,
                IsRunning: visionAudioActive),
            new(
                NLStreamingService.WindowsLoopbackDefaultDevice,
                "Audio del sistema (Predeterminado de Windows)",
                "WASAPI Loopback · todo el sonido del PC",
                IsMonitor: true,
                IsRunning: true)
        };

        try
        {
            EnumerateEndpoints(EDataFlow.Render, list);
        }
        catch
        {
        }

        list.Add(new NLStreamAudioSourceOption(
            NLStreamingService.WindowsMicDefaultDevice,
            "Micrófono predeterminado de Windows",
            "WASAPI · entrada predeterminada",
            IsMonitor: false,
            IsRunning: true));

        try
        {
            EnumerateEndpoints(EDataFlow.Capture, list);
        }
        catch
        {
        }

        return list;
    }

    public static INLStreamAudioSession? CreateSession(
        NLStreamSettings settings,
        string deviceId,
        bool isMicrophone,
        Func<VEAudioManager?> visionAudioResolver,
        Action<string>? onWarning = null)
    {
        string clean = deviceId?.Trim() ?? "";

        if (isMicrophone)
        {
            if (string.IsNullOrEmpty(clean) ||
                string.Equals(clean, NLStreamingService.WindowsMicDefaultDevice, StringComparison.OrdinalIgnoreCase))
            {
                return new WasapiAudioSession(loopback: false, endpointId: null, onWarning);
            }

            if (clean.StartsWith(NLStreamingService.WindowsMicPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string id = clean[NLStreamingService.WindowsMicPrefix.Length..].Trim();
                bool isDefault = id.Length == 0 || string.Equals(id, "default", StringComparison.OrdinalIgnoreCase);
                return new WasapiAudioSession(loopback: false, isDefault ? null : id, onWarning);
            }

            // Nombre explícito de DirectShow (legado): dejar que ffmpeg lo abra vía -f dshow.
            return null;
        }

        // Audio principal (sistema / VisionEngine)
        if (string.Equals(clean, NLStreamingService.VisionEngineAudioDevice, StringComparison.OrdinalIgnoreCase))
        {
            return new VisionEngineAudioSession(visionAudioResolver, fallbackToWasapi: false, onWarning);
        }

        if (string.IsNullOrEmpty(clean))
        {
            if (settings.VideoSource == NLStreamVideoSource.VisionEngine)
            {
                // En VisionEngine, usar el PCM directo del teléfono (incluso si el monitoreo local está en Mute)
                // y caer a WASAPI Loopback si el audio de VisionEngine no está activo.
                return new VisionEngineAudioSession(visionAudioResolver, fallbackToWasapi: true, onWarning);
            }
            return new WasapiAudioSession(loopback: true, endpointId: null, onWarning);
        }

        if (string.Equals(clean, NLStreamingService.WindowsLoopbackDefaultDevice, StringComparison.OrdinalIgnoreCase))
        {
            return new WasapiAudioSession(loopback: true, endpointId: null, onWarning);
        }

        if (clean.StartsWith(NLStreamingService.WindowsLoopbackPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string id = clean[NLStreamingService.WindowsLoopbackPrefix.Length..].Trim();
            bool isDefault = id.Length == 0 || string.Equals(id, "default", StringComparison.OrdinalIgnoreCase);
            return new WasapiAudioSession(loopback: true, isDefault ? null : id, onWarning);
        }

        // Dispositivo explícito DirectShow (legado).
        return null;
    }

    private static void EnumerateEndpoints(EDataFlow flow, List<NLStreamAudioSourceOption> target)
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        IMMDevice? defaultDevice = null;
        try
        {
            Type? type = Type.GetTypeFromCLSID(ClsidMmDeviceEnumerator);
            if (type is null) return;
            enumerator = Activator.CreateInstance(type) as IMMDeviceEnumerator;
            if (enumerator is null) return;

            string? defaultId = null;
            if (enumerator.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out defaultDevice) == 0 && defaultDevice is not null)
            {
                if (defaultDevice.GetId(out string? id) == 0)
                    defaultId = id;
            }

            if (enumerator.EnumAudioEndpoints(flow, DeviceStateActive, out collection) != 0 || collection is null)
                return;

            if (collection.GetCount(out uint count) != 0)
                return;

            bool isRender = flow == EDataFlow.Render;
            string prefix = isRender ? NLStreamingService.WindowsLoopbackPrefix : NLStreamingService.WindowsMicPrefix;
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (uint i = 0; i < count; i++)
            {
                IMMDevice? device = null;
                try
                {
                    if (collection.Item(i, out device) != 0 || device is null)
                        continue;
                    if (device.GetId(out string? id) != 0 || string.IsNullOrWhiteSpace(id))
                        continue;
                    if (!seenIds.Add(id))
                        continue;

                    string name = ReadFriendlyName(device) ?? (isRender ? $"Salida {i + 1}" : $"Micrófono {i + 1}");
                    bool isDef = defaultId is not null && string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                    string label = isDef ? $"{name} (Predeterminado)" : name;
                    string detail = isRender ? "WASAPI Loopback · salida Windows" : "WASAPI · micrófono Windows";

                    target.Add(new NLStreamAudioSourceOption(
                        prefix + id,
                        label,
                        detail,
                        IsMonitor: isRender,
                        IsRunning: isDef,
                        IsDefaultSinkMonitor: false));
                }
                finally
                {
                    ReleaseCom(device);
                }
            }
        }
        finally
        {
            ReleaseCom(defaultDevice);
            ReleaseCom(collection);
            ReleaseCom(enumerator);
        }
    }

    private static string? ReadFriendlyName(IMMDevice device)
    {
        IPropertyStore? store = null;
        try
        {
            if (device.OpenPropertyStore(StgmRead, out store) != 0 || store is null)
                return null;
            PropertyKey key = PkeyDeviceFriendlyName;
            if (store.GetValue(ref key, out PropVariant pv) != 0)
                return null;
            try
            {
                if (pv.Vt == VtLpwstr && pv.Val1 != IntPtr.Zero)
                    return Marshal.PtrToStringUni(pv.Val1)?.Trim();
                return null;
            }
            finally
            {
                PropVariantClear(ref pv);
            }
        }
        finally
        {
            ReleaseCom(store);
        }
    }

    private static void ReleaseCom(object? comObj)
    {
        if (comObj is not null && Marshal.IsComObject(comObj))
        {
            try { Marshal.ReleaseComObject(comObj); } catch { }
        }
    }

    /// <summary>
    /// Captura directa del audio PCM16LE 48 kHz estéreo decodificado por VisionEngine.
    /// Si <c>fallbackToWasapi</c> está activo y VisionEngine no tiene audio corriendo,
    /// conmuta automáticamente a WASAPI Loopback para no dejar la transmisión muda.
    /// </summary>
    private sealed class VisionEngineAudioSession : INLStreamAudioSession
    {
        private readonly Func<VEAudioManager?> _resolver;
        private readonly bool _fallbackToWasapi;
        private readonly Action<string>? _onWarning;
        private readonly object _gate = new();
        private NLStreamAudioChunkHandler? _sink;
        private VEAudioManager? _hookedAudio;
        private WasapiAudioSession? _fallbackWasapi;
        private System.Threading.Timer? _pollTimer;
        private long _lastVisionFrameTicks;
        private bool _disposed;

        public VisionEngineAudioSession(
            Func<VEAudioManager?> resolver,
            bool fallbackToWasapi,
            Action<string>? onWarning)
        {
            _resolver = resolver;
            _fallbackToWasapi = fallbackToWasapi;
            _onWarning = onWarning;
        }

        public void Start(NLStreamAudioChunkHandler onPcm16Le)
        {
            lock (_gate)
            {
                if (_disposed) return;
                _sink = onPcm16Le;
                AttachOrRefresh();
                if (_fallbackToWasapi && (_hookedAudio is null || _hookedAudio.StatusVE.State != VEAudioStates.Streaming))
                {
                    StartFallbackLocked();
                }
                _pollTimer = new System.Threading.Timer(_ =>
                {
                    lock (_gate)
                    {
                        if (_disposed) return;
                        AttachOrRefresh();
                        bool veStreaming = _hookedAudio?.StatusVE.State == VEAudioStates.Streaming &&
                            (Environment.TickCount64 - Volatile.Read(ref _lastVisionFrameTicks)) < 1500;
                        if (_fallbackToWasapi)
                        {
                            if (!veStreaming && _fallbackWasapi is null)
                                StartFallbackLocked();
                            else if (veStreaming && _fallbackWasapi is not null)
                                StopFallbackLocked();
                        }
                    }
                }, null, 500, 500);
            }
        }

        private void AttachOrRefresh()
        {
            VEAudioManager? current = _resolver();
            if (ReferenceEquals(current, _hookedAudio))
                return;

            if (_hookedAudio is not null)
            {
                _hookedAudio.FrameDecodedVE -= OnVisionAudioFrame;
                _hookedAudio = null;
            }

            if (current is not null)
            {
                current.FrameDecodedVE += OnVisionAudioFrame;
                _hookedAudio = current;
            }
        }

        private void StartFallbackLocked()
        {
            if (_fallbackWasapi is not null || _sink is null) return;
            var wasapi = new WasapiAudioSession(loopback: true, endpointId: null, _onWarning);
            _fallbackWasapi = wasapi;
            wasapi.Start(pcm =>
            {
                // Solo emitir WASAPI si VisionEngine no envió audio recientemente.
                if (Environment.TickCount64 - Volatile.Read(ref _lastVisionFrameTicks) < 250)
                    return;
                _sink?.Invoke(pcm);
            });
        }

        private void StopFallbackLocked()
        {
            WasapiAudioSession? old = _fallbackWasapi;
            _fallbackWasapi = null;
            old?.Dispose();
        }

        private void OnVisionAudioFrame(object? sender, VEAudioFrame frame)
        {
            if (_disposed) return;
            byte[] pcm = frame.Pcm16Le;
            if (pcm is null || pcm.Length == 0) return;

            Volatile.Write(ref _lastVisionFrameTicks, Environment.TickCount64);
            NLStreamAudioChunkHandler? sink = _sink;
            if (sink is null) return;

            if (frame.SampleRate == TargetSampleRate && frame.Channels == TargetChannels)
            {
                sink(pcm);
                return;
            }

            byte[] converted = ConvertPcm16ToTarget(pcm, frame.SampleRate, frame.Channels);
            if (converted.Length > 0)
                sink(converted);
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                _pollTimer?.Dispose();
                _pollTimer = null;
                if (_hookedAudio is not null)
                {
                    _hookedAudio.FrameDecodedVE -= OnVisionAudioFrame;
                    _hookedAudio = null;
                }
                StopFallbackLocked();
                _sink = null;
            }
        }
    }

    /// <summary>
    /// Captura WASAPI en hilo MTA dedicado (Loopback de salida o Capture de micrófono)
    /// con conversión automática a PCM16LE 48 kHz estéreo y reconexión ante cambio de dispositivo.
    /// </summary>
    private sealed class WasapiAudioSession : INLStreamAudioSession
    {
        private readonly bool _loopback;
        private readonly string? _endpointId;
        private readonly Action<string>? _onWarning;
        private readonly ManualResetEventSlim _stopEvent = new(false);
        private Thread? _thread;
        private int _disposed;

        public WasapiAudioSession(bool loopback, string? endpointId, Action<string>? onWarning)
        {
            _loopback = loopback;
            _endpointId = string.IsNullOrWhiteSpace(endpointId) ? null : endpointId.Trim();
            _onWarning = onWarning;
        }

        public void Start(NLStreamAudioChunkHandler onPcm16Le)
        {
            if (Volatile.Read(ref _disposed) != 0) return;
            _thread = new Thread(() => CaptureLoop(onPcm16Le))
            {
                IsBackground = true,
                Name = _loopback ? "NOVORA-WASAPI-Loopback" : "NOVORA-WASAPI-Mic"
            };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        private void CaptureLoop(NLStreamAudioChunkHandler onPcm16Le)
        {
            int coInit = CoInitializeEx(IntPtr.Zero, CoInitMultithreaded);
            bool comInitialized = coInit is 0 or 1;
            bool warned = false;
            try
            {
                while (!_stopEvent.IsSet)
                {
                    bool shouldRetry = RunSingleDeviceCapture(onPcm16Le, ref warned);
                    if (!shouldRetry || _stopEvent.IsSet)
                        break;
                    _stopEvent.Wait(500);
                }
            }
            catch (Exception ex)
            {
                if (!warned && !_stopEvent.IsSet)
                    _onWarning?.Invoke($"Captura de audio Windows detenida: {ex.Message}");
            }
            finally
            {
                if (comInitialized)
                    CoUninitialize();
            }
        }

        private bool RunSingleDeviceCapture(NLStreamAudioChunkHandler onPcm16Le, ref bool warned)
        {
            IMMDeviceEnumerator? enumerator = null;
            IMMDevice? device = null;
            IAudioClient? audioClient = null;
            IAudioCaptureClient? captureClient = null;
            IntPtr mixFormatPtr = IntPtr.Zero;
            bool started = false;

            try
            {
                Type? enumType = Type.GetTypeFromCLSID(ClsidMmDeviceEnumerator);
                if (enumType is null)
                    return false;
                enumerator = Activator.CreateInstance(enumType) as IMMDeviceEnumerator;
                if (enumerator is null)
                    return false;

                int hr;
                if (_endpointId is not null)
                {
                    hr = enumerator.GetDevice(_endpointId, out device);
                    if (hr != 0 || device is null)
                    {
                        // Si el endpoint guardado desapareció, intentar con el dispositivo predeterminado.
                        EDataFlow flow = _loopback ? EDataFlow.Render : EDataFlow.Capture;
                        hr = enumerator.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out device);
                    }
                }
                else
                {
                    EDataFlow flow = _loopback ? EDataFlow.Render : EDataFlow.Capture;
                    ERole role = _loopback ? ERole.Multimedia : ERole.Communications;
                    hr = enumerator.GetDefaultAudioEndpoint(flow, role, out device);
                    if (hr != 0 && !_loopback)
                        hr = enumerator.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out device);
                }

                if (hr != 0 || device is null)
                {
                    if (!warned)
                    {
                        warned = true;
                        _onWarning?.Invoke(_loopback
                            ? "No se detectó una salida de audio activa en Windows para capturar sonido."
                            : "No se detectó un micrófono activo en Windows.");
                    }
                    return true;
                }

                Guid audioClientIid = IidIAudioClient;
                hr = device.Activate(ref audioClientIid, ClsCtxAll, IntPtr.Zero, out object? rawClient);
                if (hr != 0 || rawClient is not IAudioClient client)
                    return true;
                audioClient = client;

                hr = audioClient.GetMixFormat(out mixFormatPtr);
                if (hr != 0 || mixFormatPtr == IntPtr.Zero)
                    return true;

                WasapiWaveFormat format = ParseWaveFormat(mixFormatPtr);
                if (format.SampleRate <= 0 || format.Channels <= 0 || format.BitsPerSample <= 0)
                    return false;

                uint flags = _loopback ? AudclntStreamFlagsLoopback : 0;
                const long bufferDuration100Ns = 1_000_000; // 100 ms
                hr = audioClient.Initialize(
                    AudioClientShareModeShared,
                    flags,
                    bufferDuration100Ns,
                    0,
                    mixFormatPtr,
                    IntPtr.Zero);
                if (hr != 0)
                {
                    if (!warned)
                    {
                        warned = true;
                        _onWarning?.Invoke($"WASAPI no pudo inicializar la captura de audio (0x{hr:X8}).");
                    }
                    return hr == AudclntEDeviceInvalidated;
                }

                Guid captureIid = IidIAudioCaptureClient;
                hr = audioClient.GetService(ref captureIid, out object? rawCapture);
                if (hr != 0 || rawCapture is not IAudioCaptureClient cap)
                    return true;
                captureClient = cap;

                hr = audioClient.Start();
                if (hr != 0)
                    return hr == AudclntEDeviceInvalidated;
                started = true;
                warned = false;

                var converter = new WasapiPcmConverter(format);
                byte[]? rawScratch = null;

                while (!_stopEvent.IsSet)
                {
                    hr = captureClient.GetNextPacketSize(out uint packetFrames);
                    if (hr == AudclntEDeviceInvalidated)
                        return true;
                    if (hr != 0)
                        return true;

                    if (packetFrames == 0)
                    {
                        _stopEvent.Wait(10);
                        continue;
                    }

                    while (packetFrames > 0 && !_stopEvent.IsSet)
                    {
                        hr = captureClient.GetBuffer(out IntPtr dataPtr, out uint numFrames, out uint bufFlags, out _, out _);
                        if (hr == AudclntEDeviceInvalidated)
                            return true;
                        if (hr != 0)
                            return true;

                        try
                        {
                            if (numFrames > 0)
                            {
                                bool silent = (bufFlags & AudclntBufferFlagsSilent) != 0 || dataPtr == IntPtr.Zero;
                                int byteCount = checked((int)numFrames * format.BlockAlign);
                                if (silent)
                                {
                                    ReadOnlySpan<byte> outPcm = converter.ConvertSilence((int)numFrames);
                                    if (!outPcm.IsEmpty)
                                        onPcm16Le(outPcm);
                                }
                                else
                                {
                                    if (rawScratch is null || rawScratch.Length < byteCount)
                                        rawScratch = new byte[byteCount];
                                    Marshal.Copy(dataPtr, rawScratch, 0, byteCount);
                                    ReadOnlySpan<byte> outPcm = converter.Convert(rawScratch.AsSpan(0, byteCount), (int)numFrames);
                                    if (!outPcm.IsEmpty)
                                        onPcm16Le(outPcm);
                                }
                            }
                        }
                        finally
                        {
                            captureClient.ReleaseBuffer(numFrames);
                        }

                        hr = captureClient.GetNextPacketSize(out packetFrames);
                        if (hr != 0)
                            return true;
                    }
                }

                return false;
            }
            finally
            {
                if (started && audioClient is not null)
                {
                    try { audioClient.Stop(); } catch { }
                }
                if (mixFormatPtr != IntPtr.Zero)
                    Marshal.FreeCoTaskMem(mixFormatPtr);
                ReleaseCom(captureClient);
                ReleaseCom(audioClient);
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _stopEvent.Set();
            Thread? t = _thread;
            if (t is not null && t.IsAlive && !ReferenceEquals(t, Thread.CurrentThread))
            {
                try { t.Join(1000); } catch { }
            }
            _stopEvent.Dispose();
        }
    }

    internal readonly record struct WasapiWaveFormat(
        int SampleRate,
        int Channels,
        int BitsPerSample,
        int BlockAlign,
        bool IsFloat);

    private static WasapiWaveFormat ParseWaveFormat(IntPtr ptr)
    {
        WaveFormatEx wf = Marshal.PtrToStructure<WaveFormatEx>(ptr);
        bool isFloat = wf.wFormatTag == WaveFormatIeeeFloat;
        if (wf.wFormatTag == WaveFormatExtensible && wf.cbSize >= 22)
        {
            Guid subFormat = Marshal.PtrToStructure<Guid>(IntPtr.Add(ptr, 24));
            isFloat = subFormat == KsDataFormatSubtypeIeeeFloat;
            if (!isFloat && subFormat != KsDataFormatSubtypePcm)
                isFloat = wf.wBitsPerSample == 32;
        }
        int blockAlign = wf.nBlockAlign > 0 ? wf.nBlockAlign : wf.nChannels * (wf.wBitsPerSample / 8);
        return new WasapiWaveFormat((int)wf.nSamplesPerSec, wf.nChannels, wf.wBitsPerSample, blockAlign, isFloat);
    }

    internal static byte[] ConvertPcm16ToTarget(ReadOnlySpan<byte> pcm16, int sampleRate, int channels)
    {
        if (pcm16.IsEmpty || sampleRate <= 0 || channels <= 0)
            return Array.Empty<byte>();
        int frameBytes = channels * 2;
        int frames = pcm16.Length / frameBytes;
        if (frames <= 0)
            return Array.Empty<byte>();
        var converter = new WasapiPcmConverter(new WasapiWaveFormat(sampleRate, channels, 16, frameBytes, IsFloat: false));
        return converter.Convert(pcm16[..(frames * frameBytes)], frames).ToArray();
    }

    /// <summary>
    /// Convierte paquetes WASAPI (float32 / int16 / int24 / int32, N canales, cualquier frecuencia)
    /// a PCM16LE 48 kHz estéreo continuo con remuestreo lineal sin cortes entre bloques.
    /// </summary>
    internal sealed class WasapiPcmConverter
    {
        private readonly WasapiWaveFormat _format;
        private readonly double _step;
        private float[] _stereoScratch = Array.Empty<float>();
        private byte[] _outScratch = Array.Empty<byte>();
        private float _prevL;
        private float _prevR;
        private bool _hasPrev;
        private double _phase;

        public WasapiPcmConverter(WasapiWaveFormat format)
        {
            _format = format;
            _step = (double)format.SampleRate / TargetSampleRate;
        }

        public ReadOnlySpan<byte> ConvertSilence(int inputFrames)
        {
            if (inputFrames <= 0) return ReadOnlySpan<byte>.Empty;
            int outFrames = _format.SampleRate == TargetSampleRate
                ? inputFrames
                : Math.Max(1, (int)Math.Round(inputFrames / _step));
            int outBytes = checked(outFrames * TargetChannels * 2);
            if (_outScratch.Length < outBytes)
                _outScratch = new byte[outBytes];
            Array.Clear(_outScratch, 0, outBytes);
            _prevL = 0f;
            _prevR = 0f;
            _hasPrev = true;
            _phase = 0.0;
            return _outScratch.AsSpan(0, outBytes);
        }

        public ReadOnlySpan<byte> Convert(ReadOnlySpan<byte> input, int inputFrames)
        {
            if (inputFrames <= 0 || input.IsEmpty)
                return ReadOnlySpan<byte>.Empty;

            // Vía rápida: ya es PCM16LE 48 kHz estéreo.
            if (!_format.IsFloat && _format.BitsPerSample == 16 &&
                _format.Channels == TargetChannels && _format.SampleRate == TargetSampleRate)
            {
                int bytes = inputFrames * 4;
                if (bytes <= input.Length)
                    return input[..bytes];
            }

            int stereoFloats = checked(inputFrames * 2);
            if (_stereoScratch.Length < stereoFloats)
                _stereoScratch = new float[stereoFloats];

            int bytesPerSample = Math.Max(1, _format.BitsPerSample / 8);
            int ch = _format.Channels;
            int stride = _format.BlockAlign;

            for (int f = 0; f < inputFrames; f++)
            {
                int baseOff = f * stride;
                if (baseOff + stride > input.Length)
                {
                    inputFrames = f;
                    break;
                }

                float left = ReadSample(input, baseOff, bytesPerSample, _format.IsFloat);
                float right = ch >= 2
                    ? ReadSample(input, baseOff + bytesPerSample, bytesPerSample, _format.IsFloat)
                    : left;

                // En configuraciones multicanal (5.1/7.1), mezclar suavemente el canal central (índice 2) si existe.
                if (ch >= 3)
                {
                    float center = ReadSample(input, baseOff + bytesPerSample * 2, bytesPerSample, _format.IsFloat) * 0.707f;
                    left = Math.Clamp(left + center, -1f, 1f);
                    right = Math.Clamp(right + center, -1f, 1f);
                }

                _stereoScratch[f * 2] = left;
                _stereoScratch[f * 2 + 1] = right;
            }

            if (inputFrames <= 0)
                return ReadOnlySpan<byte>.Empty;

            if (_format.SampleRate == TargetSampleRate)
            {
                int outBytes = checked(inputFrames * 4);
                if (_outScratch.Length < outBytes)
                    _outScratch = new byte[outBytes];
                for (int f = 0; f < inputFrames; f++)
                {
                    WriteInt16(_outScratch, f * 4, FloatToInt16(_stereoScratch[f * 2]));
                    WriteInt16(_outScratch, f * 4 + 2, FloatToInt16(_stereoScratch[f * 2 + 1]));
                }
                _prevL = _stereoScratch[(inputFrames - 1) * 2];
                _prevR = _stereoScratch[(inputFrames - 1) * 2 + 1];
                _hasPrev = true;
                return _outScratch.AsSpan(0, outBytes);
            }

            int maxOutFrames = Math.Max(1, (int)Math.Ceiling(inputFrames / _step) + 4);
            int maxOutBytes = checked(maxOutFrames * 4);
            if (_outScratch.Length < maxOutBytes)
                _outScratch = new byte[maxOutBytes];

            int outCount = 0;
            double pos = _phase;
            while (pos < inputFrames)
            {
                int idx = (int)Math.Floor(pos);
                float frac = (float)(pos - idx);
                float l0, r0, l1, r1;
                if (idx < 0)
                {
                    l0 = _hasPrev ? _prevL : _stereoScratch[0];
                    r0 = _hasPrev ? _prevR : _stereoScratch[1];
                    l1 = _stereoScratch[0];
                    r1 = _stereoScratch[1];
                }
                else
                {
                    int i0 = Math.Min(idx, inputFrames - 1);
                    int i1 = Math.Min(idx + 1, inputFrames - 1);
                    l0 = _stereoScratch[i0 * 2];
                    r0 = _stereoScratch[i0 * 2 + 1];
                    l1 = _stereoScratch[i1 * 2];
                    r1 = _stereoScratch[i1 * 2 + 1];
                }

                float l = l0 + (l1 - l0) * frac;
                float r = r0 + (r1 - r0) * frac;
                int off = outCount * 4;
                WriteInt16(_outScratch, off, FloatToInt16(l));
                WriteInt16(_outScratch, off + 2, FloatToInt16(r));
                outCount++;
                pos += _step;
            }

            _phase = pos - inputFrames;
            _prevL = _stereoScratch[(inputFrames - 1) * 2];
            _prevR = _stereoScratch[(inputFrames - 1) * 2 + 1];
            _hasPrev = true;
            return _outScratch.AsSpan(0, outCount * 4);
        }

        private static float ReadSample(ReadOnlySpan<byte> buf, int offset, int bytesPerSample, bool isFloat)
        {
            if (isFloat && bytesPerSample == 4)
            {
                float v = BitConverter.ToSingle(buf.Slice(offset, 4));
                return float.IsFinite(v) ? Math.Clamp(v, -1f, 1f) : 0f;
            }
            if (bytesPerSample == 2)
            {
                short s = (short)(buf[offset] | (buf[offset + 1] << 8));
                return s / 32768f;
            }
            if (bytesPerSample == 3)
            {
                int v = buf[offset] | (buf[offset + 1] << 8) | ((sbyte)buf[offset + 2] << 16);
                return v / 8388608f;
            }
            if (bytesPerSample == 4)
            {
                int v = BitConverter.ToInt32(buf.Slice(offset, 4));
                return v / 2147483648f;
            }
            return 0f;
        }

        private static short FloatToInt16(float sample)
        {
            float clamped = Math.Clamp(sample, -1f, 1f);
            int scaled = (int)Math.Round(clamped * 32767f);
            return (short)Math.Clamp(scaled, short.MinValue, short.MaxValue);
        }

        private static void WriteInt16(byte[] dst, int offset, short value)
        {
            dst[offset] = (byte)(value & 0xFF);
            dst[offset + 1] = (byte)((value >> 8) & 0xFF);
        }
    }

    private enum EDataFlow
    {
        Render = 0,
        Capture = 1,
        All = 2
    }

    private enum ERole
    {
        Console = 0,
        Multimedia = 1,
        Communications = 2
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid Fmtid;
        public uint Pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Vt;
        public ushort WReserved1;
        public ushort WReserved2;
        public ushort WReserved3;
        public IntPtr Val1;
        public IntPtr Val2;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection? ppDevices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice? ppEndpoint);

        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice? ppDevice);

        [PreserveSig]
        int RegisterEndpointNotificationCallback(IntPtr pClient);

        [PreserveSig]
        int UnregisterEndpointNotificationCallback(IntPtr pClient);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out uint pcDevices);

        [PreserveSig]
        int Item(uint nDevice, out IMMDevice? ppDevice);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(
            ref Guid iid,
            uint dwClsCtx,
            IntPtr pActivationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object? ppInterface);

        [PreserveSig]
        int OpenPropertyStore(uint stgmAccess, out IPropertyStore? ppProperties);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string? ppstrId);

        [PreserveSig]
        int GetState(out uint pdwState);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint cProps);

        [PreserveSig]
        int GetAt(uint iProp, out PropertyKey pkey);

        [PreserveSig]
        int GetValue(ref PropertyKey key, out PropVariant pv);

        [PreserveSig]
        int SetValue(ref PropertyKey key, ref PropVariant propvar);

        [PreserveSig]
        int Commit();
    }

    [ComImport]
    [Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig]
        int Initialize(
            int shareMode,
            uint streamFlags,
            long hnsBufferDuration,
            long hnsPeriodicity,
            IntPtr pFormat,
            IntPtr audioSessionGuid);

        [PreserveSig]
        int GetBufferSize(out uint pNumBufferFrames);

        [PreserveSig]
        int GetStreamLatency(out long phnsLatency);

        [PreserveSig]
        int GetCurrentPadding(out uint pNumPaddingFrames);

        [PreserveSig]
        int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr ppClosestMatch);

        [PreserveSig]
        int GetMixFormat(out IntPtr ppDeviceFormat);

        [PreserveSig]
        int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);

        [PreserveSig]
        int Start();

        [PreserveSig]
        int Stop();

        [PreserveSig]
        int Reset();

        [PreserveSig]
        int SetEventHandle(IntPtr eventHandle);

        [PreserveSig]
        int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppv);
    }

    [ComImport]
    [Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig]
        int GetBuffer(
            out IntPtr ppData,
            out uint pNumFramesToRead,
            out uint pdwFlags,
            out ulong pu64DevicePosition,
            out ulong pu64QPCPosition);

        [PreserveSig]
        int ReleaseBuffer(uint numFramesRead);

        [PreserveSig]
        int GetNextPacketSize(out uint pNumFramesInNextPacket);
    }

    private const uint CoInitMultithreaded = 0x0;

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);
}
