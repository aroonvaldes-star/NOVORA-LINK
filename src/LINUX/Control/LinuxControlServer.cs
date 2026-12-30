using NOVORA.Linux.Files;
using System.Text.Json;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using NOVORA.Linux.VisionEngine;

namespace NOVORA.Linux.Control;

internal sealed record LanInvitation(string Host, int Port, string Fingerprint, string Code, long ExpiresUnix);

internal sealed class LinuxControlServer : IAsyncDisposable
{
    private const int HandshakeTimeoutSeconds = 3;
    private const int RelayHandshakeTimeoutSeconds = 15;
    private const int MaxConcurrentClients = 32;
    private static readonly ControlOption[] BitrateOptions =
        LinuxVisionSettings.AllBitrates.Select(value => new ControlOption(value,
            value.EndsWith('K') ? $"{value[..^1]} kb/s (datos móviles)" : $"{value[..^1]} Mb/s")).ToArray();
    private static readonly ControlOption[] ProfileOptions =
    [
        new("Automatic", "Automático"),
        new("Competitive", "Competitivo"),
        new("Balanced", "Equilibrado"),
        new("Quality", "Calidad"),
        new("Custom", "Personalizado")
    ];
    private static readonly ControlOption[] ResolutionOptions =
        new[] { 480, 720, 960, 1080, 1280, 1440, 1600, 1920, 2160 }
            .Select(value => new ControlOption(value.ToString(), $"{value} px (lado mayor)")).ToArray();
    private static readonly ControlOption[] FrameRateOptions =
        LinuxVisionSettings.LegacyFrameRates
            .Select(value => new ControlOption(value.ToString(), $"{value} FPS")).ToArray();

    private sealed class PeerState
    {
        public int Active;
        public int Failures;
        public long BlockedUntil;
        public long LastSeen;
    }

    private sealed class SessionWriteState(SslStream tls, SemaphoreSlim gate, CancellationToken token)
    {
        public SslStream Tls { get; } = tls;
        public SemaphoreSlim Gate { get; } = gate;
        public CancellationToken Token { get; } = token;
        public ConcurrentDictionary<Task, byte> Pushes { get; } = new();
        public int Closed;
    }

    private readonly object _gate = new();
    private readonly ConcurrentDictionary<IPAddress, PeerState> _peers = new();
    private readonly ConcurrentDictionary<Task, byte> _handlers = new();
    private readonly ConcurrentDictionary<Task, byte> _relayTasks = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _deviceRelayCancellations = new(StringComparer.Ordinal);
    private readonly PeerState _relayPeer = new();
    private readonly SemaphoreSlim _slots = new(MaxConcurrentClients, MaxConcurrentClients);
    private readonly SemaphoreSlim _activeSessionGate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly LinuxTrustStore _store;
    private readonly IPAddress _address;
    private readonly string _transport;
    private readonly ILinuxLinkEngine? _linkEngine;
    private readonly LinuxVisionEngine? _visionEngine;
    private readonly LinuxVisionLanEngine? _visionLanEngine;
    private readonly TcpListener _listener;
    private Task _run = Task.CompletedTask;
    private TcpClient? _activeClient;
    private SslStream? _activeTls;
    private SemaphoreSlim? _activeWriteGate;
    private SessionWriteState? _activeWriteState;
    private string? _activeDeviceId;
    private string? _activeRemoteLabel;
    private CancellationTokenSource? _activeSessionCancellation;
    private CancellationTokenSource? _invitationRelayCancellation;
    private CancellationTokenSource? _veRelayBridgeCancellation;
    private CancellationTokenSource? _linkRelayBridgeCancellation;
    private bool _started;
    private bool _invitationConsumed;
    private int _disposed;
    private string _pairingCode = "";
    private string _pairingSecret = "";
    private DateTimeOffset _invitationExpiry;
    private LinuxVisionSettings _visionSettings = LinuxVisionSettings.Default;
    public event Action<LinuxVisionSettings>? VisionSettingsChanged;
    public LinuxVisionSettings VisionSettings => _visionSettings;
    public object VisionSettingsGate { get; set; } = new();
    private string _bitrate => _visionSettings.Bitrate;
    private string _profile => _visionSettings.Profile;
    private int _maxSize => _visionSettings.MaxSize;
    private int _fps => _visionSettings.Fps;
    private long _revision = 1;
    private long _videoRequestId;
    private bool _videoRequested;
    private global::NOVORA.Control.NLControlFileReceiver? _fileReceiver;
    private readonly global::NOVORA.Control.NLControlFileOutbox _fileOutbox = new();
    public event Action<string, long>? ControlFileReceived;
    public int QueueControlFiles(IReadOnlyCollection<string> paths)
    {
        int queued = _fileOutbox.Enqueue(paths);
        if (queued > 0) Publish();
        return queued;
    }
    public bool VisionRequested => _authorized && Volatile.Read(ref _videoRequested);
    public void RequestVision()
    {
        if (!_authorized) throw new InvalidOperationException("Enlaza y autoriza LINK Control primero.");
        if (HasVisionSession || VisionRequested) throw new InvalidOperationException("Detén la sesión VE actual antes de solicitar otra.");
        _videoRequested = true; Interlocked.Increment(ref _videoRequestId);
        Publish();
        StatusChanged?.Invoke(this,"Autoriza la captura en LINK Control (mantén la app visible en Android).");
    }

    public void Publish()
    {
        SessionWriteState? writeState;
        lock (_gate)
        {
            if (!_authorized || _activeTls is null || _activeWriteGate is null ||
                _activeWriteState is null || _activeSessionCancellation is null)
                return;
            writeState = _activeWriteState;
        }

        if (Volatile.Read(ref writeState.Closed) != 0 || writeState.Token.IsCancellationRequested)
            return;

        ControlReply push = new(ControlProtocol.Version, 0, true, "Estado actualizado.", CreateSnapshot());
        Task pushTask = WritePushAsync(writeState, push);
        writeState.Pushes[pushTask] = 0;
        _ = pushTask.ContinueWith(static (task, state) =>
        {
            ((ConcurrentDictionary<Task, byte>)state!).TryRemove(task, out _);
        }, writeState.Pushes, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private static async Task WriteSessionReplyAsync(
        SessionWriteState state,
        ControlReply reply,
        CancellationToken token)
    {
        await state.Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref state.Closed) != 0 || token.IsCancellationRequested)
                throw new OperationCanceledException(token);
            await ControlProtocol.WriteAsync(state.Tls, reply, token).ConfigureAwait(false);
        }
        finally
        {
            state.Gate.Release();
        }
    }

    private static async Task WritePushAsync(
        SessionWriteState state,
        ControlReply push)
    {
        try
        {
            if (Volatile.Read(ref state.Closed) != 0 || state.Token.IsCancellationRequested)
                return;
            await state.Gate.WaitAsync(state.Token).ConfigureAwait(false);
            try
            {
                if (Volatile.Read(ref state.Closed) != 0 || state.Token.IsCancellationRequested)
                    return;
                await ControlProtocol.WriteAsync(state.Tls, push, state.Token).ConfigureAwait(false);
            }
            finally
            {
                state.Gate.Release();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException or SocketException)
        {
        }
    }
    private volatile bool _authorized;
    private volatile bool _peerMobileData;
    /// <summary>The connected LINK Control negotiated «mobileDataV1».</summary>
    public bool PeerSupportsMobileData => _authorized && _peerMobileData;

    public event EventHandler<string>? StatusChanged;
    public event EventHandler? InvitationChanged;
    public bool IsAuthorized => _authorized;

    /// <summary>ExInEngine owned by the window; published in snapshots and driven by exin.* actions.</summary>
    internal NOVORA.Linux.ExIn.ILinuxExInControl? ExIn { get; set; }

    /// <summary>Current-session LinkEngine measurements; link.speedtest opens its SpeedTest.</summary>
    internal LinuxLinkMeasurements? LinkMeasurements { get; set; }

    /// <summary>Address of the authorized LINK Control peer (ExIn uses it for the ADB Wi-Fi fallback).</summary>
    public IPAddress? AuthorizedPeerAddress
    {
        get
        {
            lock (_gate)
            {
                if (!_authorized) return null;
                try { return (_activeClient?.Client.RemoteEndPoint as IPEndPoint)?.Address; }
                catch (ObjectDisposedException) { return null; }
            }
        }
    }
    public bool IsRunning => _started && Volatile.Read(ref _disposed) == 0;
    private bool UseLanVision => _transport == "LAN" && _visionLanEngine is not null;
    public bool IsVisionRunning => UseLanVision
        ? _visionLanEngine?.IsRunning == true
        : _visionEngine?.IsRunning == true;
    public bool HasVisionSession => UseLanVision
        ? _visionLanEngine?.HasSession == true
        : _visionEngine?.HasSession == true;
    public string VisionState => UseLanVision
        ? _visionLanEngine?.State ?? "Unavailable"
        : _visionEngine?.State ?? "Unavailable";
    public string VisionMessage => UseLanVision
        ? _visionLanEngine?.Message ?? "VisionEngine Linux no está disponible por esta ruta."
        : _visionEngine?.Message ?? "VisionEngine Linux no está disponible por esta ruta.";
    public LinuxVisionTelemetry? VisionTelemetry => UseLanVision
        ? _visionLanEngine?.Telemetry
        : _visionEngine?.Telemetry;
    public IReadOnlyList<TrustedDevice> TrustedDevices => _store.Devices;

    public LinuxVisionRuntime? VisionRuntime => UseLanVision ? _visionLanEngine?.Runtime : _visionEngine?.Runtime;
    public bool VisionRecording => VisionRuntime?.Recorder.IsRecording == true;

    private static void CancelRelayBridge(ref CancellationTokenSource? field)
    {
        CancellationTokenSource? previous = Interlocked.Exchange(ref field, null);
        if (previous is null) return;
        try { previous.Cancel(); } catch { }
        previous.Dispose();
    }

    public Task StopVisionAsync()
    {
        _videoRequested = false;
        CancelRelayBridge(ref _veRelayBridgeCancellation);
        return UseLanVision
            ? _visionLanEngine?.StopAsync() ?? Task.CompletedTask
            : _visionEngine?.StopAsync() ?? Task.CompletedTask;
    }

    public void ConfigureVisionSettings(string bitrate, string profile, int maxSize, int fps) =>
        ConfigureVisionSettings(_visionSettings with { Bitrate = bitrate, Profile = LinuxVisionSettings.ProfileId(profile), MaxSize = maxSize, Fps = fps });

    /// <summary>Windows CaptureAndroidMedia: capture/record availability and the recorder's own status text.</summary>
    private ControlMedia CaptureMedia()
    {
        LinuxVisionRuntime? runtime = VisionRuntime;
        if (runtime is null) return new(false, false, false, "VisionEngine no está preparado.");
        bool recording = runtime.Recorder.IsRecording;
        string status = runtime.Recorder.Status;
        string message = recording || status.StartsWith("Error", StringComparison.Ordinal) || status.Contains(".mkv", StringComparison.Ordinal)
            ? status
            : !runtime.IsStreaming ? "Para grabar: VE con H.264 activo; espera la primera imagen."
            : $"Capturas y grabaciones en {_visionSettings.RecordingDirectory}.";
        return new(runtime.IsStreaming, runtime.IsStreaming, recording, message,
            Starting: recording && status.Contains("keyframe", StringComparison.Ordinal),
            AudioIncluded: recording && runtime.AudioPlaying);
    }

    /// <summary>Windows NLControlCommands media validation + ApplyAndroidMediaAsync.</summary>
    private async Task<ControlReply> HandleMediaAsync(ControlRequest request)
    {
        if (!_authorized || VisionRuntime is not { } runtime)
            return new ControlReply(1, request.Id, false, "Inicia una sesión VE autorizada primero.", CreateSnapshot());
        if (request.Revision != Interlocked.Read(ref _revision))
            return new ControlReply(1, request.Id, false, "Los ajustes cambiaron en PC. Revisa el estado actualizado y vuelve a aplicar.", CreateSnapshot());
        if (request.Value is not null)
            return new ControlReply(1, request.Id, false, "La orden no acepta valores adicionales.", CreateSnapshot());
        ControlMedia media = CaptureMedia();
        bool available = request.Action switch
        {
            "capture" => media.CanCapture,
            "startRecording" => media.CanRecord && !media.Recording,
            _ => media.Recording
        };
        if (!available)
            return new ControlReply(1, request.Id, false, "Captura o grabación no disponible en este estado.", CreateSnapshot());
        try
        {
            string message;
            switch (request.Action)
            {
                case "capture":
                    message = "Captura guardada: " + await runtime.CaptureAsync().ConfigureAwait(false);
                    break;
                case "startRecording":
                    lock (VisionSettingsGate) runtime.StartRecording();
                    message = "Solicitud de grabación aceptada. Esperando la primera imagen; sin micrófono.";
                    break;
                default:
                    await runtime.StopRecordingAsync().ConfigureAwait(false);
                    message = runtime.Recorder.Status;
                    break;
            }
            Interlocked.Increment(ref _revision);
            return new ControlReply(1, request.Id, true, message, CreateSnapshot());
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        { return new ControlReply(1, request.Id, false, "No se completó el cambio: " + ex.Message, CreateSnapshot()); }
    }

    public void ConfigureVisionSettings(LinuxVisionSettings settings)
    {
        lock(VisionSettingsGate)
        {
        settings.Validate();
        lock (_gate)
        {
            if (VisionRecording) throw new InvalidOperationException("Detén la grabación antes de cambiar ajustes.");
            bool vsyncChanged = settings.VSync != _visionSettings.VSync;
            _visionSettings = settings;
            if (vsyncChanged) VisionRuntime?.SetVSync(settings.VSync);
            if (_visionEngine is not null) _visionEngine.Settings = settings;
            if (_visionLanEngine is not null) _visionLanEngine.Settings = settings;
            Interlocked.Increment(ref _revision);
        }

        }
    }

    public LanInvitation Invitation
    {
        get
        {
            lock (_gate)
                return new(_address.ToString(), Port, _store.Fingerprint,
                    _pairingCode, _invitationExpiry.ToUnixTimeSeconds());
        }
    }

    public ControlInvitation UsbInvitation
    {
        get
        {
            lock (_gate)
            {
                if (_transport != "USB")
                    throw new InvalidOperationException("La invitación USB no está disponible.");
                return new(1, _address.ToString(), Port, _store.Fingerprint,
                    _pairingSecret, _invitationExpiry.ToUnixTimeSeconds());
            }
        }
    }

    public LinuxControlServer(
        IPAddress address,
        LinuxTrustStore store,
        int port = ControlProtocol.Port,
        string transport = "LAN",
        bool allowLoopbackForTests = false,
        ILinuxLinkEngine? linkEngine = null,
        LinuxVisionEngine? visionEngine = null,
        LinuxVisionLanEngine? visionLanEngine = null)
    {
        if (transport is not ("LAN" or "USB") || port is < 0 or > 65535 ||
            transport == "LAN" && !LinuxLanDiscovery.IsPrivateIpv4(address) &&
                !(allowLoopbackForTests && IPAddress.IsLoopback(address)) ||
            transport == "USB" && (!IPAddress.IsLoopback(address) || port != 27214 && !allowLoopbackForTests) ||
            allowLoopbackForTests && !IPAddress.IsLoopback(address))
            throw new InvalidDataException("Selecciona una dirección IPv4 privada de la LAN.");
        _address = address;
        _transport = transport;
        _store = store;
        _linkEngine = linkEngine;
        _visionEngine = visionEngine;
        _visionLanEngine = visionLanEngine;
        if (_linkEngine is not null)
            _linkEngine.StateChanged += OnLinkStateChanged;
        if (_visionEngine is not null)
            _visionEngine.StatusChanged += OnVisionStateChanged;
        if (_visionLanEngine is not null)
            _visionLanEngine.StatusChanged += OnVisionStateChanged;
        _listener = new TcpListener(address, port);
    }

    private int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Start()
    {
        if (_started || Volatile.Read(ref _disposed) != 0)
            throw new InvalidOperationException("El servidor ya está iniciado o cerrado.");
        _listener.Start(64);
        _started = true;
        RenewAndGetInvitation();
        _run = RunAsync();
        if (_transport == "LAN")
        {
            foreach (var device in _store.Devices)
                StartRelayResumeHost(device.DeviceId);
        }
        StatusChanged?.Invoke(this, $"Control {_transport} escuchando en {_address}:{Port}.");
    }

    public LanInvitation RenewAndGetInvitation()
    {
        if (Volatile.Read(ref _disposed) != 0)
            throw new ObjectDisposedException(nameof(LinuxControlServer));
        LanInvitation invitation;
        CancellationTokenSource? previousInvitationRelay = null;
        CancellationTokenSource? invitationRelay = null;
        DateTimeOffset expiry;
        lock (_gate)
        {
            if (Volatile.Read(ref _disposed) != 0)
                throw new ObjectDisposedException(nameof(LinuxControlServer));
            _pairingCode = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
            _pairingSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            expiry = DateTimeOffset.UtcNow.AddMinutes(2);
            _invitationExpiry = expiry;
            _invitationConsumed = false;
            invitation = new(_address.ToString(), Port, _store.Fingerprint,
                _pairingCode, _invitationExpiry.ToUnixTimeSeconds());
            if (_transport == "LAN")
            {
                previousInvitationRelay = _invitationRelayCancellation;
                invitationRelay = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                _invitationRelayCancellation = invitationRelay;
            }
        }
        CancelSession(previousInvitationRelay);
        InvitationChanged?.Invoke(this, EventArgs.Empty);
        if (invitationRelay is not null)
        {
            TrackRelayTask(RunRelayHostAsync(invitation.Code, expiry, invitationRelay));
        }
        return invitation;
    }

    private void TrackRelayTask(Task task)
    {
        _relayTasks[task] = 0;
        _ = task.ContinueWith(static (completed, state) =>
        {
            var tasks = (ConcurrentDictionary<Task, byte>)state!;
            tasks.TryRemove(completed, out _);
            if (completed.IsFaulted && completed.Exception is { } error)
                Debug.WriteLine(error);
        }, _relayTasks, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void StartRelayResumeHost(string deviceId)
    {
        if (_transport != "LAN" || Volatile.Read(ref _disposed) != 0)
            return;
        CancellationTokenSource deviceCts;
        CancellationTokenSource? previous = null;
        lock (_gate)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;
            deviceCts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            _deviceRelayCancellations.AddOrUpdate(
                deviceId,
                deviceCts,
                (_, existing) =>
                {
                    previous = existing;
                    return deviceCts;
                });
        }
        CancelSession(previous);
        TrackRelayTask(RunRelayResumeHostAsync(deviceId, deviceCts));
    }

    private void CancelDeviceRelay(string deviceId)
    {
        if (_deviceRelayCancellations.TryRemove(deviceId, out CancellationTokenSource? cts))
            CancelSession(cts);
    }

    private Task RunRelayHostAsync(string code, DateTimeOffset expiresAt, CancellationTokenSource roomCts) =>
        RunRelayRoomAsync(
            code,
            () =>
            {
                lock (_gate)
                    return !_invitationConsumed && _pairingCode == code && DateTimeOffset.UtcNow <= _invitationExpiry;
            },
            roomCts,
            () =>
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_invitationRelayCancellation, roomCts))
                        _invitationRelayCancellation = null;
                }
            },
            expiresAt);

    private Task RunRelayResumeHostAsync(string deviceId, CancellationTokenSource roomCts) =>
        RunRelayRoomAsync(
            "resume-" + deviceId,
            () => _store.Contains(deviceId),
            roomCts,
            () => _deviceRelayCancellations.TryRemove(new KeyValuePair<string, CancellationTokenSource>(deviceId, roomCts)));

    private bool TryEnterRelayPeer(out long retryAfterMs)
    {
        lock (_relayPeer)
        {
            long now = Environment.TickCount64;
            if (_relayPeer.BlockedUntil > now)
            {
                retryAfterMs = _relayPeer.BlockedUntil - now;
                return false;
            }
            if (_relayPeer.Active >= 4)
            {
                retryAfterMs = 1000;
                return false;
            }
            _relayPeer.Active++;
            _relayPeer.LastSeen = now;
            retryAfterMs = 0;
            return true;
        }
    }

    private long GetRelayLockoutRemainingMs()
    {
        lock (_relayPeer)
        {
            long remaining = _relayPeer.BlockedUntil - Environment.TickCount64;
            return remaining > 0 ? remaining : 0;
        }
    }

    private async Task RunRelayRoomAsync(
        string room,
        Func<bool> shouldContinue,
        CancellationTokenSource roomCts,
        Action onExit,
        DateTimeOffset? probeExpiresAt = null)
    {
        const int MaxProbeMessageBytes = 256;
        CancellationToken ct = roomCts.Token;
        string hostSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        try
        {
            while (!ct.IsCancellationRequested && shouldContinue())
            {
                long lockoutMs = GetRelayLockoutRemainingMs();
                if (lockoutMs > 0)
                {
                    try { await Task.Delay((int)Math.Clamp(lockoutMs, 250, 30_000), ct); }
                    catch { break; }
                    continue;
                }

                using var ws = new System.Net.WebSockets.ClientWebSocket();
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                ws.Options.SetRequestHeader("X-Novora-Host-Secret", hostSecret);
                long delayMs = 1000;
                try
                {
                    using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    if (probeExpiresAt is { } expiresAt)
                    {
                        TimeSpan remaining = expiresAt - DateTimeOffset.UtcNow;
                        if (remaining <= TimeSpan.Zero)
                            break;
                        probeCts.CancelAfter(remaining);
                    }

                    string relayUri = NOVORA.Control.NLControlWebSocketStream.DefaultRelayBaseUrl + "/host?code=" + Uri.EscapeDataString(room);
                    await ws.ConnectAsync(new Uri(relayUri), probeCts.Token);
                    byte[] probe = new byte[128];
                    byte[] textBuffer = new byte[MaxProbeMessageBytes];
                    int textLen = 0;
                    bool textOverflow = false;
                    while (!probeCts.IsCancellationRequested && ws.State == System.Net.WebSockets.WebSocketState.Open && shouldContinue())
                    {
                        var res = await ws.ReceiveAsync(probe, probeCts.Token);
                        if (res.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
                        if (res.MessageType == System.Net.WebSockets.WebSocketMessageType.Text)
                        {
                            if (!textOverflow && res.Count > 0)
                            {
                                if (textLen + res.Count <= textBuffer.Length)
                                {
                                    Buffer.BlockCopy(probe, 0, textBuffer, textLen, res.Count);
                                    textLen += res.Count;
                                }
                                else
                                {
                                    textOverflow = true;
                                }
                            }
                            if (!res.EndOfMessage)
                                continue;

                            bool peerJoined = !textOverflow &&
                                textLen == 22 &&
                                Encoding.UTF8.GetString(textBuffer, 0, textLen) == "__NOVORA_PEER_JOINED__";
                            textLen = 0;
                            textOverflow = false;

                            if (peerJoined)
                            {
                                if (!TryEnterRelayPeer(out long retryAfterMs))
                                {
                                    delayMs = Math.Clamp(retryAfterMs, 500, 30_000);
                                    break;
                                }

                                bool handoffStarted = false;
                                try
                                {
                                    using var stream = new global::NOVORA.Control.NLControlWebSocketStream(ws);
                                    handoffStarted = true;
                                    await HandleStreamAsync(stream, null, _relayPeer, "Relay");
                                }
                                finally
                                {
                                    if (!handoffStarted)
                                        ExitPeer(_relayPeer);
                                }
                                break;
                            }
                        }
                        else
                        {
                            while (!res.EndOfMessage && !probeCts.IsCancellationRequested && ws.State == System.Net.WebSockets.WebSocketState.Open)
                            {
                                res = await ws.ReceiveAsync(probe, probeCts.Token);
                                if (res.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
                            }
                            if (res.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
                        }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch { }
                if (!shouldContinue() || ct.IsCancellationRequested) break;
                try { await Task.Delay((int)delayMs, ct); } catch { break; }
            }
        }
        finally
        {
            onExit();
            roomCts.Dispose();
        }
    }

    public async Task DisconnectRevokedDeviceAsync(string deviceId)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        CancelDeviceRelay(deviceId);
        await _activeSessionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            TcpClient? active;
            CancellationTokenSource? sessionCancellation;
            lock (_gate)
            {
                if (!string.Equals(_activeDeviceId, deviceId, StringComparison.Ordinal))
                    return;
                active = _activeClient;
                sessionCancellation = _activeSessionCancellation;
                _activeClient = null;
                _activeDeviceId = null;
                _activeSessionCancellation = null;
                _authorized = false;
            }

            CancelSession(sessionCancellation);
            active?.Dispose();
            List<Exception>? errors = null;
            try
            {
                if (_visionEngine is not null)
                    await _visionEngine.StopAsync().ConfigureAwait(false);
                if (_visionLanEngine is not null)
                    await _visionLanEngine.StopAsync().ConfigureAwait(false);
            }
            catch (Exception ex) { (errors ??= []).Add(ex); }
            try
            {
                if (_linkEngine is not null)
                    await _linkEngine.StopAsync().ConfigureAwait(false);
            }
            catch (Exception ex) { (errors ??= []).Add(ex); }

            if (errors is not null)
                throw new AggregateException("No se liberaron todos los motores tras revocar el dispositivo.", errors);
            StatusChanged?.Invoke(this, $"Acceso revocado; sesión y motores detenidos por {_transport}.");
        }
        finally
        {
            _activeSessionGate.Release();
        }
    }

    private async Task RunAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
                IPAddress? remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
                if (remote is null)
                {
                    client.Dispose();
                    continue;
                }
                if (!TryEnterPeer(remote, out PeerState? peer) || peer is null)
                {
                    client.Dispose();
                    continue;
                }
                if (!_slots.Wait(0))
                {
                    ExitPeer(peer);
                    client.Dispose();
                    continue;
                }

                Task handler = HandleClientAsync(client, remote, peer);
                _handlers[handler] = 0;
                _ = handler.ContinueWith(static (task, state) =>
                {
                    var handlers = (ConcurrentDictionary<Task, byte>)state!;
                    handlers.TryRemove(task, out _);
                    if (task.IsFaulted && task.Exception is { } error)
                        Debug.WriteLine(error);
                }, _handlers, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (_stop.IsCancellationRequested) { }
        catch (SocketException) when (_stop.IsCancellationRequested) { }
        finally
        {
            TcpClient? active;
            lock (_gate)
            {
                active = _activeClient;
                _activeClient = null;
                _authorized = false;
            }
            active?.Dispose();
            StatusChanged?.Invoke(this, $"El servidor de control {_transport} se detuvo.");
        }
    }

    private bool TryEnterPeer(IPAddress address, out PeerState? state)
    {
        IPAddress key = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (_peers.Count >= 1024 && !_peers.ContainsKey(key))
        {
            foreach (KeyValuePair<IPAddress, PeerState> pair in _peers)
            {
                lock (pair.Value)
                {
                    if (pair.Value.Active == 0 &&
                        Environment.TickCount64 - pair.Value.LastSeen >= TimeSpan.FromMinutes(5).TotalMilliseconds)
                        _peers.TryRemove(pair.Key, out _);
                }
            }
            if (_peers.Count >= 1024)
            {
                state = null;
                return false;
            }
        }

        state = _peers.GetOrAdd(key, _ => new PeerState());
        lock (state)
        {
            long now = Environment.TickCount64;
            if (state.BlockedUntil > now || state.Active >= 4)
                return false;
            state.Active++;
            state.LastSeen = now;
            return true;
        }
    }

    private static void ExitPeer(PeerState state)
    {
        lock (state)
        {
            if (state.Active > 0)
                state.Active--;
            state.LastSeen = Environment.TickCount64;
        }
    }

    private async Task HandleClientAsync(TcpClient client, IPAddress remote, PeerState peer)
    {
        client.NoDelay = true;
        await HandleStreamAsync(client.GetStream(), client, peer, remote.ToString());
    }

    private async Task HandleStreamAsync(Stream rawStream, TcpClient? client, PeerState? peer, string remoteLabel)
    {
        bool authenticated = false;
        CancellationTokenSource? sessionCancellation = null;
        SessionWriteState? sessionWriteState = null;
        SslStream? tls = null;
        try
        {
            tls = new SslStream(rawStream, false);
            using var handshake = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            handshake.CancelAfter(TimeSpan.FromSeconds(client is null ? RelayHandshakeTimeoutSeconds : HandshakeTimeoutSeconds));
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = _store.Certificate,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, handshake.Token);

            ControlRequest hello = await ControlProtocol.ReadAsync<ControlRequest>(tls, handshake.Token);
            if (hello.Version != ControlProtocol.Version || hello.Id <= 0 ||
                string.IsNullOrEmpty(hello.Action) || hello.Action.Length > 64)
            {
                await ControlProtocol.WriteAsync(tls,
                    new ControlReply(ControlProtocol.Version, hello.Id, false, "Solicitud de control no válida."),
                    handshake.Token);
                return;
            }

            bool paired = TryConsumeInvitation(hello);
            bool resumed = hello.Action == "resume" && _store.Authenticate(hello.Value, hello.Code);
            if (!paired && !resumed)
            {
                await ControlProtocol.WriteAsync(tls,
                    new ControlReply(ControlProtocol.Version, hello.Id, false,
                        "Autorización rechazada. Genera un enlace nuevo en NOVORA-LINK para Linux."),
                    handshake.Token);
                return;
            }

            string? deviceId = resumed ? hello.Value : null;
            TcpClient? previous;
            CancellationTokenSource? previousSession;
            sessionCancellation = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            sessionWriteState = new SessionWriteState(tls, new SemaphoreSlim(1, 1), sessionCancellation.Token);
            await _activeSessionGate.WaitAsync(handshake.Token).ConfigureAwait(false);
            try
            {
                lock (_gate)
                {
                    _authorized = true;
                    previous = _activeClient;
                    previousSession = _activeSessionCancellation;
                    _activeClient = client;
                    _activeTls = tls;
                    _activeWriteGate = sessionWriteState.Gate;
                    _activeWriteState = sessionWriteState;
                    _activeDeviceId = deviceId;
                    _activeRemoteLabel = remoteLabel;
                    _activeSessionCancellation = sessionCancellation;
                }
            }
            finally { _activeSessionGate.Release(); }
            CancelSession(previousSession);
            previous?.Dispose();
            authenticated = true;
            StatusChanged?.Invoke(this, resumed
                ? $"Dispositivo de confianza conectado por {_transport}: {remoteLabel}."
                : $"Nuevo dispositivo enlazado por {_transport}: {remoteLabel}.");

            await WriteSessionReplyAsync(sessionWriteState,
                new ControlReply(ControlProtocol.Version, hello.Id, true,
                    paired ? $"Conectado a NOVORA-LINK por {_transport}." : "Dispositivo de confianza conectado.",
                    CreateSnapshot()),
                sessionCancellation.Token);

            long lastId = hello.Id;
            bool enrollmentUsed = false;
            while (!sessionCancellation.IsCancellationRequested)
            {
                ControlRequest request = await ControlProtocol.ReadAsync<ControlRequest>(
                    tls, sessionCancellation.Token);
                if (request.Version != ControlProtocol.Version || request.Id <= lastId ||
                    request.Code is not null || string.IsNullOrEmpty(request.Action) || request.Action.Length > 64)
                    throw new InvalidDataException("Secuencia de control no válida.");
                lastId = request.Id;
                if (deviceId is not null && !_store.Contains(deviceId))
                    throw new AuthenticationException("La confianza del dispositivo fue revocada.");

                ControlReply reply = await HandleRequestAsync(
                    request, paired, enrollmentUsed, sessionCancellation.Token);
                if (request.Action == "trust.enroll" && reply.Success && reply.TrustedPc is not null)
                {
                    deviceId = reply.TrustedPc.DeviceId;
                    enrollmentUsed = true;
                    lock (_gate)
                    {
                        if (_activeTls == tls)
                            _activeDeviceId = deviceId;
                    }
                }
                await WriteSessionReplyAsync(sessionWriteState, reply, sessionCancellation.Token);
            }

        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (OperationCanceledException) when (sessionCancellation?.IsCancellationRequested == true) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or AuthenticationException or
                                   SocketException or ObjectDisposedException or System.Text.Json.JsonException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine(ex);
            StatusChanged?.Invoke(this, $"Se cerró la sesión por un error interno del control {_transport}.");
        }
        finally
        {
            bool endedCurrentSession = false;
            lock (_gate)
            {
                if (_activeTls == tls)
                {
                    _activeClient = null;
                    _activeTls = null;
                    _activeWriteGate = null;
                    _activeWriteState = null;
                    _activeDeviceId = null;
                    _activeSessionCancellation = null;
                    _authorized = false;
                    _videoRequested = false;
                    _peerMobileData = false;
                    endedCurrentSession = true;
                }
            }
            CancelSession(sessionCancellation);
            if (endedCurrentSession)
            {
                if (!_stop.IsCancellationRequested)
                {
                    try { await StopVisionAsync().ConfigureAwait(false); }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                                               ObjectDisposedException or AggregateException)
                    {
                        StatusChanged?.Invoke(this,
                            $"No se liberó VisionEngine después de cerrar el control {_transport}: {ex.Message}");
                    }
                    if (_linkEngine is not null)
                    {
                        try { await _linkEngine.StopAsync().ConfigureAwait(false); }
                        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                                                   ObjectDisposedException or AggregateException)
                        {
                            StatusChanged?.Invoke(this,
                                $"No se liberó LinkEngine después de cerrar el control {_transport}: {ex.Message}");
                        }
                    }
                }
            }
            if (peer is not null)
            lock (peer)
            {
                peer.Active = Math.Max(0, peer.Active - 1);
                peer.LastSeen = Environment.TickCount64;
                if (!authenticated && !_stop.IsCancellationRequested)
                {
                    peer.Failures++;
                    if (peer.Failures >= 5)
                    {
                        peer.Failures = 0;
                        peer.BlockedUntil = Environment.TickCount64 + (long)TimeSpan.FromSeconds(30).TotalMilliseconds;
                    }
                }
                else if (authenticated)
                {
                    peer.Failures = 0;
                    peer.BlockedUntil = 0;
                }
            }
            if (client is not null) _slots.Release();
            client?.Dispose();
            if (sessionWriteState is not null)
            {
                Interlocked.Exchange(ref sessionWriteState.Closed, 1);
                await sessionWriteState.Gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    tls?.Dispose();
                    tls = null;
                }
                finally
                {
                    sessionWriteState.Gate.Release();
                }
                Task[] pendingPushes = sessionWriteState.Pushes.Keys.ToArray();
                if (pendingPushes.Length > 0)
                {
                    try { await Task.WhenAll(pendingPushes).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
                    catch { }
                }
                sessionWriteState.Gate.Dispose();
            }
            else
            {
                tls?.Dispose();
            }
            sessionCancellation?.Dispose();
            if (authenticated && !IsAuthorized && !_stop.IsCancellationRequested)
                StatusChanged?.Invoke(this, $"Dispositivo desconectado; NOVORA-LINK sigue disponible por {_transport}.");
        }
    }

    private bool TryConsumeInvitation(ControlRequest hello)
    {
        lock (_gate)
        {
            bool invitationOpen = !_invitationConsumed && DateTimeOffset.UtcNow < _invitationExpiry;
            bool authorized = _transport switch
            {
                "LAN" => hello.Action == "pair.lan" &&
                    hello.Code is { Length: 6 } && hello.Code.All(char.IsAsciiDigit) &&
                    CryptographicOperations.FixedTimeEquals(
                        Encoding.ASCII.GetBytes(hello.Code), Encoding.ASCII.GetBytes(_pairingCode)),
                "USB" => hello.Action == "pair" &&
                    hello.Code is { Length: 64 } && hello.Code.All(Uri.IsHexDigit) &&
                    CryptographicOperations.FixedTimeEquals(
                        SHA256.HashData(Encoding.UTF8.GetBytes(hello.Code)),
                        SHA256.HashData(Encoding.UTF8.GetBytes(_pairingSecret))),
                _ => false
            };
            if (!invitationOpen || !authorized)
                return false;
            _invitationConsumed = true;
            return true;
        }
    }

    private async Task<ControlReply> HandleRequestAsync(
        ControlRequest request, bool paired, bool enrollmentUsed, CancellationToken sessionToken)
    {
        if (request.Action == "get")
            return new ControlReply(ControlProtocol.Version, request.Id, true,
                "Estado de NOVORA-LINK para Linux.", CreateSnapshot());

        if (global::NOVORA.Control.NLControlFileReceiver.IsFileAction(request.Action))
        {
            if (!_authorized) return new ControlReply(1, request.Id, false, "Requiere sesión autorizada.");
            try
            {
                if (_fileReceiver is null)
                {
                    _fileReceiver = new global::NOVORA.Control.NLControlFileReceiver(global::NOVORA.Control.NLControlFileStorage.PcRoot);
                    _fileReceiver.Received += (dest, bytes) => ControlFileReceived?.Invoke(dest, bytes);
                }
                string msg = await Task.Run(() => _fileReceiver.HandleAsync(request.Action, request.Value, sessionToken), sessionToken).ConfigureAwait(false);
                return new ControlReply(1, request.Id, true, msg, CreateSnapshot());
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or InvalidOperationException or FormatException)
            { return new ControlReply(1, request.Id, false, ex.Message, CreateSnapshot()); }
        }

        if (global::NOVORA.Control.NLControlFileOutbox.IsPullAction(request.Action))
        {
            if (!_authorized) return new ControlReply(1, request.Id, false, "Requiere sesión autorizada.");
            try
            {
                string payload = await Task.Run(() => _fileOutbox.HandlePullAsync(request.Action, request.Value, sessionToken), sessionToken).ConfigureAwait(false);
                return new ControlReply(1, request.Id, true, "OK", CreateSnapshot(), Value: payload);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or InvalidOperationException or FormatException)
            { return new ControlReply(1, request.Id, false, ex.Message, CreateSnapshot()); }
        }

        if (request.Action is "network.capabilities" or "network.policy")
        {
            if (!_authorized) return new ControlReply(1,request.Id,false,"Requiere sesión autorizada.");
            try
            {
                if (request.Action=="network.capabilities")
                {
                    LinuxFilesNetwork.ValidateCapabilities(request.Value ?? "");
                    // Additive «mobileDataV1»: only a LINK Control that announces it receives mobile offers.
                    _peerMobileData = LinuxFilesNetwork.AdvertisesMobileData(request.Value ?? "");
                    return new ControlReply(1,request.Id,true,"Capacidades FILES confirmadas.",CreateSnapshot());
                }
                if (VisionRuntime?.Files.IsConnected!=true) throw new IOException("FILES V2 no está conectado.");
                var allocation=LinuxFilesNetwork.Allocate(request.Value ?? "",VisionRuntime.Generation,Interlocked.Read(ref _revision),_transport);
                return new ControlReply(1,request.Id,true,"Presupuesto FILES de la sesión actual.",CreateSnapshot(),Value:JsonSerializer.Serialize(allocation));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or InvalidOperationException or FormatException)
            { return new ControlReply(1,request.Id,false,ex.Message,CreateSnapshot()); }
        }
        if (request.Action=="applyVideoSettings")
        {
        lock(VisionSettingsGate)
        {
            if (!_authorized || request.Revision!=Interlocked.Read(ref _revision) || VisionRecording)
                return new ControlReply(1,request.Id,false,"Los ajustes cambiaron o hay una grabación activa; consulta el estado.",CreateSnapshot());
            try
            {
                var changes=JsonSerializer.Deserialize<ControlVideoChanges>(request.Value ?? "") ?? throw new InvalidDataException("Ajustes vacíos.");
                if (changes.Audio is not ("Pc" or "Disabled") || changes.PresentationMode is not ("Window" or "Fullscreen") ||
                    !uint.TryParse(changes.Monitor,out uint monitor) || (monitor!=0 && monitor!=_visionSettings.MonitorId) ||
                    !int.TryParse(changes.Resolution,out int size) || !int.TryParse(changes.Fps,out int fps))
                    throw new InvalidDataException("Salida o ajustes de captura inválidos.");
                var proposed=_visionSettings with { Profile=LinuxVisionSettings.ProfileId(changes.Profile),Bitrate=changes.Bitrate,MaxSize=size,Fps=fps,
                    AudioEnabled=changes.Audio!="Disabled",MonitorId=monitor,MonitorName=monitor==0 ? "" : _visionSettings.MonitorName,Fullscreen=changes.PresentationMode=="Fullscreen" };
                if (proposed.Profile!=_visionSettings.Profile)
                {
                    var preset=LinuxVisionSettings.ForProfile(proposed.Profile, _visionSettings);
                    proposed=proposed with { Acceleration=preset.Acceleration,HardwareBackend=preset.HardwareBackend,CustomAcceleration=null,LowLatency=preset.LowLatency,VSync=preset.VSync };
                }
                if (proposed.Profile=="Custom")
                    proposed=proposed.WithSavedCustomProfile();
                proposed.Validate();
                if (VisionSettingsChanged is not null) VisionSettingsChanged.Invoke(proposed); else ConfigureVisionSettings(proposed);
                return new ControlReply(1,request.Id,true,"Ajustes guardados para la siguiente captura.",CreateSnapshot());
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or InvalidOperationException or UnauthorizedAccessException)
            { return new ControlReply(1,request.Id,false,ex.Message,CreateSnapshot()); }

        }
    }

        if (request.Action is "capture" or "startRecording" or "stopRecording")
            return await HandleMediaAsync(request).ConfigureAwait(false);

        if (request.Action == "audio")
        {
        lock(VisionSettingsGate)
        {
            // Windows NLControlCommands + ApplyAndroidControl "audio": options from the snapshot,
            // same revision guard; Linux opens the audio device when the next VE session starts.
            if (!_authorized)
                return new ControlReply(1, request.Id, false, "VisionEngine requiere una sesión autorizada.", CreateSnapshot());
            if (request.Revision != Interlocked.Read(ref _revision))
                return new ControlReply(1, request.Id, false, "Los ajustes cambiaron en PC. Revisa el estado actualizado y vuelve a aplicar.", CreateSnapshot());
            if (request.Value is not ("Pc" or "Disabled"))
                return new ControlReply(1, request.Id, false, "Valor no admitido por esta PC.", CreateSnapshot());
            if (VisionRecording)
                return new ControlReply(1, request.Id, false, "Detén la grabación antes de cambiar ajustes.", CreateSnapshot());
            try
            {
                var proposed = _visionSettings with { AudioEnabled = request.Value == "Pc" };
                if (VisionSettingsChanged is not null) VisionSettingsChanged.Invoke(proposed); else ConfigureVisionSettings(proposed);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
            { return new ControlReply(1, request.Id, false, "No se completó el cambio: " + ex.Message, CreateSnapshot()); }
            return new ControlReply(1, request.Id, true,
                "Salida guardada; requiere iniciar o reiniciar el video para activar esta configuración de audio.", CreateSnapshot());
        }
        }

        if (request.Action is "files.acquire" or "files.cancelLease")
        {
            if (!_authorized || VisionRuntime is not { } runtime)
                return new ControlReply(1,request.Id,false,"Inicia una sesión VE autorizada primero.",CreateSnapshot());
            try
            {
                string? value=null;
                switch (request.Action)
                {
                    case "files.acquire": value=runtime.Files.Acquire(request.Value ?? ""); break;
                    case "files.cancelLease": value=runtime.Files.CancelLease(request.Value ?? ""); break;
                }
                return new ControlReply(1,request.Id,true,"Acción VE completada.",CreateSnapshot(),Value:value);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or System.Text.Json.JsonException)
            { return new ControlReply(1,request.Id,false,ex.Message,CreateSnapshot()); }
        }

        if (request.Action is "bitrate" or "profile" or "resolution" or "fps")
        {
        lock(VisionSettingsGate)
        {
            if (!_authorized)
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    "VisionEngine requiere una sesión autorizada.", CreateSnapshot());
            if (request.Revision != Interlocked.Read(ref _revision))
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    "Los ajustes cambiaron en PC. Revisa el estado actualizado y vuelve a aplicar.", CreateSnapshot());

            string[] allowed = request.Action switch
            {
                "bitrate" => BitrateOptions.Select(option => option.Value).ToArray(),
                "profile" => ProfileOptions.Select(option => option.Value).ToArray(),
                "resolution" => ResolutionOptions.Select(option => option.Value).ToArray(),
                "fps" => FrameRateOptions.Select(option => option.Value).ToArray(),
                _ => []
            };
            if (request.Value is null || !allowed.Contains(request.Value, StringComparer.Ordinal))
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    "Valor de VisionEngine no admitido por esta PC.", CreateSnapshot());

            if (VisionRecording)
                return new ControlReply(1, request.Id, false, "Detén la grabación antes de cambiar ajustes.", CreateSnapshot());
            LinuxVisionSettings proposed = request.Action switch
            {
                "bitrate" => (_visionSettings with { Bitrate = request.Value }).WithSavedCustomProfile(),
                "profile" => LinuxVisionSettings.ForProfile(request.Value, _visionSettings) with {
                    AudioEnabled = _visionSettings.AudioEnabled, AudioDeviceId = _visionSettings.AudioDeviceId,
                    MonitorId = _visionSettings.MonitorId, MonitorName = _visionSettings.MonitorName, AudioDeviceName = _visionSettings.AudioDeviceName, Fullscreen = _visionSettings.Fullscreen,
                    RemoteInput = _visionSettings.RemoteInput, RecordingDirectory = _visionSettings.RecordingDirectory,
                    ReceiveDirectory = _visionSettings.ReceiveDirectory, CustomVideoProfile = _visionSettings.CustomVideoProfile },
                "resolution" => (_visionSettings with { MaxSize = int.Parse(request.Value) }).WithSavedCustomProfile(),
                "fps" => (_visionSettings with { Fps = int.Parse(request.Value) }).WithSavedCustomProfile(),
                _ => _visionSettings
            };
            try
            {
                if (VisionSettingsChanged is not null) VisionSettingsChanged.Invoke(proposed);
                else ConfigureVisionSettings(proposed);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
            { return new ControlReply(1, request.Id, false, ex.Message, CreateSnapshot()); }
            return new ControlReply(ControlProtocol.Version, request.Id, true,
                "Ajuste de VisionEngine actualizado.", CreateSnapshot());

        }
    }

        if (request.Action == "trust.enroll")
        {
            if (!paired || enrollmentUsed)
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    "Recordar requiere un enlace LAN nuevo.");
            try
            {
                (string id, string token) = _store.Enroll(request.Value ?? "");
                if (_transport == "LAN") StartRelayResumeHost(id);
                var trustedPc = new TrustedPc(Environment.MachineName, _address.ToString(),
                    Port, _store.Fingerprint, id, token, _transport);
                return new ControlReply(ControlProtocol.Version, request.Id, true,
                    "NOVORA-LINK para Linux guardado como PC de confianza.", TrustedPc: trustedPc);
            }
            catch (InvalidDataException ex)
            {
                return new ControlReply(ControlProtocol.Version, request.Id, false, ex.Message);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    "No se pudo guardar la confianza del teléfono en el perfil Linux.");
            }
        }

        if (request.Action is "pair" or "pair.lan" or "resume" ||
            request.Action.StartsWith("trust.", StringComparison.Ordinal))
            return new ControlReply(ControlProtocol.Version, request.Id, false,
                "Acción de confianza no permitida.");

        if (request.Action == "restartVideo")
        {
            if (!_authorized || !HasVisionSession)
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    "El video está detenido. Solicita una nueva captura desde LINK Control.", CreateSnapshot());
            try
            {
                await StopVisionAsync();
                return new ControlReply(ControlProtocol.Version, request.Id, true,
                    "VisionEngine se detuvo. Android solicitará la captura para reiniciarlo.", CreateSnapshot());
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                                       System.ComponentModel.Win32Exception or SocketException)
            {
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    $"No se pudo reiniciar VisionEngine: {ex.Message}", CreateSnapshot());
            }
        }

        if (request.Action is "startAppVideo" or "startVideo" or "startVideoLan")
        {
            bool lanRequest = request.Action == "startVideoLan";
            if (!_authorized ||
                lanRequest && (!UseLanVision || _visionLanEngine is null) ||
                !lanRequest && (_transport != "USB" || _visionEngine is null))
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    lanRequest
                        ? "VisionEngine LAN requiere una sesión LAN autorizada."
                        : "VisionEngine Linux requiere una sesión USB autorizada.", CreateSnapshot());
            try
            {
                bool mobile = _visionSettings.IsMobile;
                // An older LINK Control would reject a mobile-data offer: never send one it did not negotiate.
                if (mobile && !_peerMobileData)
                    throw new InvalidOperationException(
                        "El perfil de datos móviles requiere LINK Control 1.4.125 o superior. Elige otro perfil o actualiza la app.");
                bool audioEnabled = !mobile && _visionSettings.AudioEnabled && request.Value != "video-only";
                string offer = lanRequest
                    ? await _visionLanEngine!.StartAsync(
                        audioEnabled: audioEnabled,
                        cancellationToken: sessionToken,
                        bitrate: ParseBitrate(_bitrate),
                        maxSize: _maxSize,
                        fps: _fps,
                        mobileData: mobile)
                    : await _visionEngine!.StartAsync(
                        sessionToken,
                        ParseBitrate(_bitrate),
                        _maxSize,
                        _fps,
                        mobileData: mobile,
                        audioEnabled: audioEnabled);
                _videoRequested = false;
                if (lanRequest && _activeRemoteLabel == "Relay")
                {
                    var bridgeCts = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
                    CancelRelayBridge(ref _veRelayBridgeCancellation);
                    _veRelayBridgeCancellation = bridgeCts;
                    try
                    {
                        offer = await NOVORA.Control.NLControlWebSocketStream.BridgeVeOfferToRelayAsync(offer, bridgeCts.Token);
                    }
                    catch
                    {
                        await StopVisionAsync();
                        throw;
                    }
                }
                return new ControlReply(ControlProtocol.Version, request.Id, true,
                    lanRequest
                        ? "VisionEngine LAN está esperando la autorización de captura."
                        : "VisionEngine Linux está esperando el flujo de pantalla autorizado.",
                    CreateSnapshot(), Value: offer);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                                       System.ComponentModel.Win32Exception or SocketException or
                                       OperationCanceledException or UnauthorizedAccessException)
            {
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    $"No se pudo iniciar VisionEngine: {ex.Message}", CreateSnapshot());
            }
        }

        if (request.Action == "stopVideo")
        {
            if (!_authorized || !HasVisionSession)
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    "No hay una sesión VisionEngine para detener.", CreateSnapshot());
            try
            {
                await StopVisionAsync();
                return new ControlReply(ControlProtocol.Version, request.Id, true,
                    "VisionEngine detenido.", CreateSnapshot());
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                                       System.ComponentModel.Win32Exception or SocketException)
            {
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    $"No se pudo detener VisionEngine: {ex.Message}", CreateSnapshot());
            }
        }

        if (request.Action == "startLink")
        {
            if (!_authorized || _linkEngine is null ||
                request.Value is not null && request.Value != _transport)
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    $"LinkEngine Linux requiere una sesión {_transport} autorizada y disponible.", CreateSnapshot());
            try
            {
                string offer = await _linkEngine.StartAsync(sessionToken);
                if (_transport == "LAN" && _activeRemoteLabel == "Relay")
                {
                    var bridgeCts = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
                    CancelRelayBridge(ref _linkRelayBridgeCancellation);
                    _linkRelayBridgeCancellation = bridgeCts;
                    try
                    {
                        offer = await NOVORA.Control.NLControlWebSocketStream.BridgeLinkOfferToRelayAsync(offer, bridgeCts.Token);
                    }
                    catch
                    {
                        CancelRelayBridge(ref _linkRelayBridgeCancellation);
                        await _linkEngine.StopAsync();
                        throw;
                    }
                }
                return new ControlReply(ControlProtocol.Version, request.Id, true,
                    _transport == "LAN"
                        ? "LinkEngine LAN preparado. Android abrirá el canal DATA TLS autenticado."
                        : "Inicio de LinkEngine aceptado. Esperando la conexión CONTROL y el túnel DATA de Android.",
                    CreateSnapshot(), Value: offer);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                                       System.ComponentModel.Win32Exception or SocketException or
                                       OperationCanceledException)
            {
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    $"No se pudo iniciar LinkEngine por {_transport}: {ex.Message}", CreateSnapshot());
            }
        }

        if (request.Action == "stopLink")
        {
            if (!_authorized || _linkEngine is null || !_linkEngine.IsStarted)
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    $"No hay una sesión LinkEngine {_transport} para detener.", CreateSnapshot());
            try
            {
                CancelRelayBridge(ref _linkRelayBridgeCancellation);
                await _linkEngine.StopAsync();
                return new ControlReply(ControlProtocol.Version, request.Id, true,
                    "LinkEngine detenido.", CreateSnapshot());
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
                                       System.ComponentModel.Win32Exception or SocketException)
            {
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    $"No se pudo detener LinkEngine: {ex.Message}", CreateSnapshot());
            }
        }

        if (request.Action == "link.speedtest")
        {
            // Windows NLControlCommands + StartLinkTunnelTest.
            if (!_authorized || request.Value is not null || _linkEngine?.IsConnected != true || LinkMeasurements is null)
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    "Inicia LinkEngine antes de medir el túnel.", CreateSnapshot());
            try
            {
                string url = LinkMeasurements.Begin(_linkEngine);
                LinkMeasurements.SetTunnelStatus("SpeedTest preparado. Ejecútalo en el navegador de Android.");
                return new ControlReply(ControlProtocol.Version, request.Id, true,
                    "Abre la prueba del túnel en Android.", CreateSnapshot(), Value: url);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Net.Sockets.SocketException or ObjectDisposedException)
            {
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    "No se pudo preparar la prueba del túnel: " + ex.Message, CreateSnapshot());
            }
        }

        if (request.Action is "exin.start" or "exin.mode" or "exin.synchronize")
        {
            if (!_authorized || ExIn is null)
                return new ControlReply(ControlProtocol.Version, request.Id, false,
                    ExIn is null ? "ExInEngine todavía no está inicializado." : "Requiere sesión autorizada.",
                    CreateSnapshot());
            (bool success, string exInMessage) = await ExIn.HandleAsync(request.Action, request.Value, sessionToken);
            return new ControlReply(ControlProtocol.Version, request.Id, success, exInMessage, CreateSnapshot());
        }

        string message = request.Action switch
        {
            "file.begin" or "file.chunk" or "file.end" or "file.cancel" or
                "files.acquire" or "files.cancelLease" =>
                "La transferencia de archivos aún no está integrada en la aplicación Linux.",
            _ => "La acción aún no está disponible en NOVORA-LINK para Linux."
        };
        return new ControlReply(ControlProtocol.Version, request.Id, false,
            message, CreateSnapshot());
    }

    private ControlSnapshot CreateSnapshot()
    {
        lock(VisionSettingsGate)
        {
        bool videoRunning = IsVisionRunning;
        bool videoCanStop = _authorized && HasVisionSession;
        bool videoCanStart = _authorized && (UseLanVision
            ? _visionLanEngine is not null && !_visionLanEngine.HasSession
            : _transport == "USB" && _visionEngine is not null && !_visionEngine.HasSession);
        return new ControlSnapshot(
        Revision: Interlocked.Read(ref _revision),
        PcName: Environment.MachineName,
        PcVersion: $"{PlatformRuntime.PlatformName} preview · LINK Control protocol v1",
        Bitrate: _bitrate,
        Profile: _profile,
        AudioOutput: _visionSettings.AudioEnabled ? "Pc" : "Disabled",
        ActiveAudioOutput: VisionRuntime?.AudioPlaying == true ? "Pc" : "Disabled",
        VideoRunning: videoRunning,
        Bitrates: BitrateOptions,
        Profiles: ProfileOptions,
        AudioOutputs: [new("Pc", $"Salida de {PlatformRuntime.PlatformName}"), new("Disabled", "Desactivado")],
        Engines: new ControlEngines(
            VideoCanStart: videoCanStart,
            VideoCanStop: videoCanStop,
            LinkCanStart: _authorized && _linkEngine is not null && !_linkEngine.IsStarted,
            LinkCanStop: _authorized && _linkEngine?.IsStarted == true,
            LinkRunning: _linkEngine?.IsConnected == true,
            LinkState: _linkEngine?.State ?? "Unavailable",
            LinkMessage: _linkEngine?.Message ??
                $"LinkEngine Linux no está disponible por esta ruta {_transport}.",
            DeviceName: "",
            VideoState: VisionState,
            VideoMessage: VisionMessage,
            VisionTelemetry: VisionTelemetry,
            VideoAuthorizationRequested: _authorized && _videoRequested,
            VideoAuthorizationRequestId: Interlocked.Read(ref _videoRequestId),
            ExInState: ExIn?.EngineState.State ?? "NotDetected",
            ExInMessage: ExIn?.EngineState.Message ?? "ExInEngine todavía no está inicializado.",
            ExInCanStart: _authorized && ExIn?.EngineState.CanStart == true),
        VideoSettings: new ControlVideoSettings(
            _maxSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _fps.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ResolutionOptions,
            FrameRateOptions, Monitor: _visionSettings.MonitorId.ToString(),
            Monitors: _visionSettings.MonitorId==0 ? [new("0","Predeterminado del sistema")] : [new("0","Predeterminado del sistema"),new(_visionSettings.MonitorId.ToString(),"Monitor seleccionado en Linux")],
            CanApplyTogether: true, PresentationMode: _visionSettings.Fullscreen ? "Fullscreen" : "Window",
            PresentationModes: [new("Window","Ventana"),new("Fullscreen","Pantalla completa")]),
        Media: CaptureMedia(),
        FileSharing: true,
        Capabilities: new { Version=1, FilesWireVersions=new[]{2} },
        ExIn: ExIn?.CaptureSnapshot(),
        PendingPcFiles: _fileOutbox.Count,
        Acceleration: CaptureAcceleration());

        }
    }

    private ControlAcceleration CaptureAcceleration()
    {
        string requested = _visionSettings.Acceleration.ToString();
        string selected = _visionSettings.HardwareBackend ?? requested;
        string active = VisionRuntime?.DecoderBackend ?? "Unavailable";
        bool confirmed = VisionRuntime is not null &&
            !string.IsNullOrWhiteSpace(active) &&
            !string.Equals(active, "Unavailable", StringComparison.OrdinalIgnoreCase);
        bool fellBack = confirmed &&
            !string.Equals(_visionSettings.Acceleration.ToString(), "Software", StringComparison.OrdinalIgnoreCase) &&
            active.StartsWith("software", StringComparison.OrdinalIgnoreCase);
        string evidence = confirmed
            ? $"LinuxVisionRuntime decoder activo: {active}"
            : "Sin sesión VisionEngine activa.";
        return new ControlAcceleration(
            Requested: requested,
            Selected: selected,
            Active: active,
            Confirmed: confirmed,
            Evidence: evidence,
            FallbackReason: fellBack ? "Decodificación revertida a software." : null);
    }

    private static int ParseBitrate(string bitrate) => LinuxVisionSettings.ParseBitrate(bitrate);

    private void OnLinkStateChanged(object? sender, EventArgs e) =>
        StatusChanged?.Invoke(this, _linkEngine?.Message ?? "Estado de LinkEngine actualizado.");

    private void OnVisionStateChanged(object? sender, EventArgs e) =>
        StatusChanged?.Invoke(this, VisionMessage);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        CancelRelayBridge(ref _veRelayBridgeCancellation);
        CancelRelayBridge(ref _linkRelayBridgeCancellation);
        CancellationTokenSource? invitationRelay;
        TcpClient? active;
        CancellationTokenSource? sessionCancellation;
        lock (_gate)
        {
            invitationRelay = _invitationRelayCancellation;
            _invitationRelayCancellation = null;
            active = _activeClient;
            sessionCancellation = _activeSessionCancellation;
            _activeClient = null;
            _activeDeviceId = null;
            _activeSessionCancellation = null;
            _authorized = false;
        }
        _stop.Cancel();
        CancelSession(invitationRelay);
        foreach (string deviceId in _deviceRelayCancellations.Keys.ToArray())
            CancelDeviceRelay(deviceId);
        CancelSession(sessionCancellation);
        _listener.Stop();
        active?.Dispose();
        if (_linkEngine is not null)
            _linkEngine.StateChanged -= OnLinkStateChanged;
        if (_visionEngine is not null)
        {
            _visionEngine.StatusChanged -= OnVisionStateChanged;
            await _visionEngine.DisposeAsync();
        }
        if (_visionLanEngine is not null)
        {
            _visionLanEngine.StatusChanged -= OnVisionStateChanged;
            await _visionLanEngine.DisposeAsync();
        }
        await _run;
        Task[] handlers = _handlers.Keys.ToArray();
        if (handlers.Length > 0)
        {
            try { await Task.WhenAll(handlers).WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (TimeoutException) { }
        }
        Task[] relayTasks = _relayTasks.Keys.ToArray();
        if (relayTasks.Length > 0)
        {
            try { await Task.WhenAll(relayTasks).WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException) { }
        }
        SemaphoreSlim? remainingWriteGate;
        lock (_gate)
        {
            remainingWriteGate = _activeWriteGate;
            _activeWriteGate = null;
            _activeWriteState = null;
            _activeTls = null;
        }
        remainingWriteGate?.Dispose();
        _slots.Dispose();
        _stop.Dispose();
    }

    private static void CancelSession(CancellationTokenSource? session)
    {
        if (session is null)
            return;
        try { session.Cancel(); }
        catch (ObjectDisposedException) { }
    }
}
