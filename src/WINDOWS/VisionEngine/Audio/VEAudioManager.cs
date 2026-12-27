using NOVORA.Service;
using NOVORA.VisionEngine.Protocol;
using NOVORA.VisionEngine.Transport;
using System.IO;
using System.Net.Sockets;

namespace NOVORA.VisionEngine.Audio;

public sealed class VEAudioManager : IAsyncDisposable
{
    private readonly NLServiceNovoraPaths _paths;

    private readonly object _gateVE =
        new();

    private readonly object _playerGateVE =
        new();

    private VEAudioStatus _statusVE =
        VEAudioStatus.CreateInitialVE();

    private CancellationTokenSource? _ctsVE;
    private Task? _taskVE;

    private VEAudioDecoder? _decoderVE;
    private VEAudioPlayer? _playerVE;

    private long _packetsVE;
    private long _bytesVE;
    private long _framesVE;
    private long _pcmBytesVE;
    private long _decodeErrorsVE;
    private long _playbackErrorsVE;
    private long _rawSequenceVE;

    private long _lastStatusPublishMsVE;

    private string _selectedOutputVE =
        VEAudioOutput.DefaultValueVE;

    private int _privacyProtectedVE;
    private int _mutedVE;
    private bool _disposedVE;

    public VEAudioManager(
        NLServiceNovoraPaths paths)
    {
        _paths =
            paths ??
            throw new ArgumentNullException(
                nameof(paths));
    }

    public event EventHandler<VEAudioStatus>?
        StatusChangedVE;

    public event EventHandler<VEAudioFrame>?
        FrameDecodedVE;

    public VEAudioStatus StatusVE
    {
        get
        {
            lock (_gateVE)
            {
                return _statusVE;
            }
        }
    }

    /// <summary>
    /// Salida solicitada por NOVORA.
    ///
    /// Si AudioVE ya está reproduciendo, cambiar esta propiedad
    /// mueve inmediatamente el stream SDL al nuevo endpoint.
    /// </summary>
    public string SelectedOutputVE
    {
        get
        {
            lock (_gateVE)
            {
                return _selectedOutputVE;
            }
        }

        set
        {
            ChangeOutputVE(
                value);
        }
    }

    public bool IsPrivacyProtectedVE =>
        Volatile.Read(ref _privacyProtectedVE) != 0;

    public bool IsMutedVE =>
        Volatile.Read(ref _mutedVE) != 0;

    public void SetMutedVE(bool muted)
    {
        int next = muted ? 1 : 0;
        int previous = Interlocked.Exchange(ref _mutedVE, next);
        if (previous == next || !muted)
            return;

        lock (_playerGateVE)
        {
            if (_playerVE is not null)
            {
                try { _playerVE.ClearQueuedAudioVE(); }
                catch { }
            }
        }
    }

    public void SetPrivacyProtectedVE(bool protectedVE)
    {
        int next = protectedVE ? 1 : 0;
        int previous = Interlocked.Exchange(ref _privacyProtectedVE, next);
        if (previous == next || !protectedVE)
            return;

        lock (_playerGateVE)
        {
            if (_playerVE is not null)
            {
                try { _playerVE.ClearQueuedAudioVE(); }
                catch { }
            }
        }
    }

    public string ActiveOutputVE
    {
        get
        {
            lock (_playerGateVE)
            {
                if (_playerVE is not null)
                    return _playerVE.BoundDeviceNameVE;
            }

            lock (_gateVE)
            {
                return _selectedOutputVE;
            }
        }
    }

    public void ChangeOutputVE(
        string? selectedOutput)
    {
        ThrowIfDisposedVE();

        string normalized =
            string.IsNullOrWhiteSpace(
                selectedOutput)
                ? VEAudioOutput.DefaultValueVE
                : selectedOutput.Trim();

        lock (_gateVE)
        {
            _selectedOutputVE =
                normalized;
        }

        /*
         * La desactivación completa requiere reiniciar la sesión,
         * porque también afecta el AudioEnabled del servidor Android.
         */
        if (
            string.Equals(
                normalized,
                VEAudioOutput.DisabledValueVE,
                StringComparison.OrdinalIgnoreCase)
        )
        {
            if (!HasPlayerVE())
                return;

            PublishVE(
                StatusVE.State,
                StatusVE.Codec,
                null,
                true,
                "Salida AudioVE marcada como desactivada; se aplicará al reiniciar VisionEngine.");

            return;
        }

        string? boundDeviceName = null;
        bool switched = false;
        Exception? switchError = null;

        lock (_playerGateVE)
        {
            VEAudioPlayer? player =
                _playerVE;

            /*
             * Si todavía no hay player o ya fue detenido, sólo guardamos la selección.
             * StartAsync() la utilizará al abrir AudioVE.
             */
            if (player is null)
                return;

            try
            {
                player.SwitchOutputVE(
                    normalized);
                boundDeviceName =
                    player.BoundDeviceNameVE;
                switched = true;
            }
            catch (Exception ex)
            {
                switchError = ex;
            }
        }

        if (switched)
        {
            PublishVE(
                StatusVE.State,
                StatusVE.Codec,
                null,
                true,
                $"AudioVE → {boundDeviceName}.");
            return;
        }

        if (switchError is not null)
        {
            Interlocked.Increment(
                ref _playbackErrorsVE);

            PublishVE(
                StatusVE.State,
                StatusVE.Codec,
                switchError.Message,
                true,
                $"No se pudo cambiar la salida AudioVE: {switchError.Message}");

            throw switchError;
        }
    }

    public async Task StartAsync(
        Stream stream,
        bool playbackEnabled,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposedVE();
        ArgumentNullException.ThrowIfNull(stream);
        if (_taskVE is not null)
            throw new InvalidOperationException("Audio VisionEngine ya está iniciado.");

        ResetVE();

        PublishVE(
            VEAudioStates.Opening,
            null,
            null,
            playbackEnabled,
            "Abriendo audio VisionEngine.");

        VEAudioDemuxer demuxer =
            new(stream);

        VEProtocolCodec codec =
            await demuxer
                .OpenAsync(
                    cancellationToken)
                .ConfigureAwait(false);

        if (
            codec ==
            VEProtocolCodec.Disabled
        )
        {
            PublishVE(
                VEAudioStates.Disabled,
                codec,
                null,
                false,
                "Android deshabilitó el stream de audio VisionEngine.");

            return;
        }

        if (
            codec ==
            VEProtocolCodec.ConfigurationError
        )
        {
            throw new InvalidOperationException(
                "Android reportó error de configuración de audio VisionEngine.");
        }

        VEAudioDecoder? decoder = null;
        VEAudioPlayer? player = null;
        CancellationTokenSource? cts = null;

        try
        {
            if (codec != VEProtocolCodec.Raw)
            {
                decoder = new(_paths);
                decoder.InitializeVE(codec);
            }

            if (playbackEnabled)
            {
                string output;

                lock (_gateVE)
                {
                    output =
                        _selectedOutputVE;
                }

                player =
                    new VEAudioPlayer(
                        _paths);

                player.OpenVE(
                    output);
            }

            cts =
                new CancellationTokenSource();

            string outputMessage =
                player is null
                    ? "reproducción desactivada"
                    : $"salida '{player.BoundDeviceNameVE}'";

            lock (_playerGateVE)
            {
                ThrowIfDisposedVE();
                _playerVE = player;
            }

            _decoderVE = decoder;
            _ctsVE = cts;

            PublishVE(
                VEAudioStates.Streaming,
                codec,
                null,
                playbackEnabled,
                $"Audio {codec} VisionEngine activo; {outputMessage}.");

            _taskVE =
                RunVE(
                    demuxer,
                    decoder,
                    codec,
                    cts.Token);
        }
        catch
        {
            lock (_playerGateVE)
            {
                if (ReferenceEquals(_playerVE, player))
                    _playerVE = null;
            }
            if (ReferenceEquals(_decoderVE, decoder))
                _decoderVE = null;
            if (ReferenceEquals(_ctsVE, cts))
                _ctsVE = null;

            cts?.Dispose();
            player?.Dispose();
            decoder?.Dispose();
            throw;
        }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cts =
            _ctsVE;

        Task? task =
            _taskVE;

        _ctsVE =
            null;

        _taskVE =
            null;

        cts?.Cancel();

        if (task is not null)
        {
            try
            {
                await task
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
            }
        }

        cts?.Dispose();

        lock (_playerGateVE)
        {
            VEAudioPlayer? player =
                _playerVE;

            _playerVE =
                null;

            player?.Dispose();
        }

        VEAudioDecoder? decoder =
            Interlocked.Exchange(ref _decoderVE, null);

        decoder?.Dispose();

        PublishVE(
            VEAudioStates.Stopped,
            StatusVE.Codec,
            null,
            false,
            "Audio VisionEngine detenido.");
    }

    private async Task RunVE(
        VEAudioDemuxer demuxer,
        VEAudioDecoder? decoder,
        VEProtocolCodec codec,
        CancellationToken cancellationToken)
    {
        try
        {
            while (
                !cancellationToken
                    .IsCancellationRequested)
            {
                VEAudioPacket packet =
                    await demuxer
                        .ReadPacketAsync(
                            cancellationToken)
                        .ConfigureAwait(false);

                Interlocked.Increment(
                    ref _packetsVE);

                Interlocked.Add(
                    ref _bytesVE,
                    packet.LengthVE);

                if (packet.IsConfiguration)
                {
                    PublishSnapshotVE(
                        codec);

                    continue;
                }

                IReadOnlyList<VEAudioFrame>
                    frames;

                try
                {
                    frames = codec == VEProtocolCodec.Raw
                        ? DecodeRawVE(packet)
                        : decoder!.DecodeVE(packet);
                }
                catch
                {
                    Interlocked.Increment(
                        ref _decodeErrorsVE);

                    throw;
                }

                foreach (
                    VEAudioFrame frame in frames)
                {
                    Interlocked.Increment(
                        ref _framesVE);

                    Interlocked.Add(
                        ref _pcmBytesVE,
                        frame.Pcm16Le.Length);

                    bool expose =
                        Volatile.Read(ref _privacyProtectedVE) == 0;

                    bool muted =
                        Volatile.Read(ref _mutedVE) != 0;

                    if (expose && !muted)
                    {
                        lock (_playerGateVE)
                        {
                            VEAudioPlayer? currentPlayer =
                                _playerVE;

                            if (currentPlayer is not null)
                            {
                                try
                                {
                                    /*
                                     * El mismo objeto VEAudioPlayer continúa existiendo
                                     * cuando SwitchOutputVE cambia de endpoint.
                                     */
                                    currentPlayer.QueueVE(
                                        frame.Pcm16Le);
                                }
                                catch
                                {
                                    Interlocked.Increment(
                                        ref _playbackErrorsVE);

                                    throw;
                                }
                            }
                        }
                    }

                    if (expose)
                    {
                        FrameDecodedVE?.Invoke(
                            this,
                            frame);
                    }
                }

                PublishSnapshotVE(
                    codec);
            }
        }
        catch (OperationCanceledException)
            when (
                cancellationToken
                    .IsCancellationRequested)
        {
        }
        catch (EndOfStreamException)
        {
            PublishVE(
                VEAudioStates.EndOfStream,
                codec,
                null,
                HasPlayerVE(),
                "Android cerró el stream de audio VisionEngine.");
        }
        catch (Exception ex)
        {
            PublishVE(
                VEAudioStates.Failed,
                codec,
                ex.Message,
                HasPlayerVE(),
                "Falló Audio VisionEngine.");
        }
    }

    private IReadOnlyList<VEAudioFrame> DecodeRawVE(VEAudioPacket packet)
    {
        if (packet.Data.Length == 0 || packet.Data.Length % 4 != 0)
            throw new InvalidDataException("PCM16LE estéreo recibió un paquete desalineado.");
        return
        [
            new VEAudioFrame(
                Interlocked.Increment(ref _rawSequenceVE),
                packet.PresentationTimeUs,
                48000,
                2,
                packet.Data.Length / 4,
                packet.Data,
                DateTimeOffset.UtcNow)
        ];
    }

    private bool HasPlayerVE()
    {
        lock (_playerGateVE)
        {
            return _playerVE is not null;
        }
    }

    private VEAudioStats SnapshotVE()
        => new(
            Interlocked.Read(
                ref _packetsVE),

            Interlocked.Read(
                ref _bytesVE),

            Interlocked.Read(
                ref _framesVE),

            Interlocked.Read(
                ref _pcmBytesVE),

            Interlocked.Read(
                ref _decodeErrorsVE),

            Interlocked.Read(
                ref _playbackErrorsVE));

    private void PublishSnapshotVE(
        VEProtocolCodec codec)
    {
        long now =
            Environment.TickCount64;

        long previous =
            Interlocked.Read(
                ref _lastStatusPublishMsVE);

        if (
            previous != 0 &&
            now - previous < 250
        )
        {
            return;
        }

        Interlocked.Exchange(
            ref _lastStatusPublishMsVE,
            now);

        PublishVE(
            StatusVE.State,
            codec,
            StatusVE.LastError,
            HasPlayerVE(),
            StatusVE.Message);
    }

    private void PublishVE(
        VEAudioStates state,
        VEProtocolCodec? codec,
        string? error,
        bool playback,
        string message)
    {
        VEAudioStatus status =
            new(
                state,
                codec,
                SnapshotVE(),
                playback,
                DateTimeOffset.UtcNow,
                message,
                error);

        EventHandler<VEAudioStatus>?
            handler;

        lock (_gateVE)
        {
            _statusVE =
                status;

            handler =
                StatusChangedVE;
        }

        handler?.Invoke(
            this,
            status);
    }

    private void ResetVE()
    {
        _packetsVE = 0;
        _bytesVE = 0;
        _framesVE = 0;
        _pcmBytesVE = 0;
        _decodeErrorsVE = 0;
        _playbackErrorsVE = 0;
        _rawSequenceVE = 0;

        _lastStatusPublishMsVE =
            0;
    }

    private void ThrowIfDisposedVE()
        => ObjectDisposedException.ThrowIf(
            _disposedVE,
            this);

    public async ValueTask DisposeAsync()
    {
        if (_disposedVE)
        {
            return;
        }

        await StopAsync()
            .ConfigureAwait(false);

        _disposedVE =
            true;
    }
}
