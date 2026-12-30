using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
namespace NOVORA.Control;
/// <summary>Persistent pinned TLS listener. New trust is granted only by a fresh, single-use pairing session.</summary>
public sealed class NLControlTrustServer : IAsyncDisposable
{
    private const int HandshakeTimeoutSeconds = 3;
    private const int RelayHandshakeTimeoutSeconds = 15;
    private const int MaxConcurrentHandshakes = 64;
    private readonly TcpListener _listener;
    private readonly IPAddress _address;
    private readonly Func<NLControlRequest, Task<NLControlReply>> _handler;
    private readonly NLControlTrustStore _store;
    private readonly CancellationTokenSource _stop = new();
    private readonly NLControlLanPeerGuard? _peers;
    private readonly SemaphoreSlim _handshakeSlots = new(MaxConcurrentHandshakes, MaxConcurrentHandshakes);
    private readonly ConcurrentDictionary<Task, byte> _handlers = new();
    private readonly object _sessionGate = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _deviceRelayCts = new(StringComparer.Ordinal);
    private System.Threading.Timer? _expiry;
    private System.Threading.Timer? _revocationTimer;
    private CancellationTokenSource? _invitationCts;
    private readonly string _secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly string _pairingCode = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
    private readonly bool _allowPairing;
    private readonly Func<bool>? _allowRemember;
    private readonly string Transport;
    private Channel<NLControlReply>? _outgoing;
    private CancellationTokenSource? _sessionCts;
    private IDisposable? _sessionTransport;
    private string? _sessionDeviceId;
    private Task _run = Task.CompletedTask;
    private bool _started;
    private int _consumed, _disposed;
    private long _sessionGeneration;
    private volatile bool _authorized;
    public NLControlLanInvitation Invitation { get; private set; } = null!;
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public bool IsAuthorized => _authorized;
    /// <summary>IP del teléfono autorizado en este canal LAN; null si no hay sesión autorizada.</summary>
    public string? PeerHost { get; private set; }
    public bool IsClosed { get; private set; }
    public bool IsInvitationOpen => _started && !IsClosed && _allowPairing && Volatile.Read(ref _consumed) == 0 && DateTimeOffset.UtcNow.ToUnixTimeSeconds() < Invitation.ExpiresUnix;
    public string PairingCode => _allowPairing ? _pairingCode : string.Empty;
    public event EventHandler<string>? StatusChanged;
    public NLControlTrustServer(IPAddress address, Func<NLControlRequest, Task<NLControlReply>> handler, NLControlTrustStore store, int port = 27215, bool allowPairing = true, Func<bool>? allowRemember = null, string transport = "LAN")
    {
        NLControlLanInvitation.ValidateAddress(address, true);
        _address = address; _handler = handler; _store = store; _allowPairing = allowPairing;
        _allowRemember = allowRemember;
        if (transport is not ("USB" or "LAN") || transport == "USB" && (!IPAddress.IsLoopback(address) || port != NLControlProtocol.Port)) throw new ArgumentException("Transporte o destino USB inválido.");
        Transport = transport;
        // USB reverse makes every Android app appear as 127.0.0.1, so per-IP
        // failure blocking would let one app deny the legitimate client.
        _peers = transport == "LAN"
            ? new NLControlLanPeerGuard(maxConcurrentPerPeer: 4, maxFailures: 5,
                blockDuration: TimeSpan.FromSeconds(30))
            : null;
        _listener = new TcpListener(address, port);
    }
    public void Start()
    {
        if (_started || Volatile.Read(ref _disposed) != 0) throw new InvalidOperationException("Servidor ya iniciado o cerrado.");
        _listener.Start(64); _started = true;
        Invitation = new(1, _address.ToString(), Port, _store.Fingerprint, _secret, DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds());
        if (_allowPairing)
        {
            _invitationCts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            _expiry = new System.Threading.Timer(_ =>
            {
                if (!_authorized && Interlocked.Exchange(ref _consumed, 1) == 0)
                    StatusChanged?.Invoke(this, "Invitación vencida; confianza previa disponible.");
                TryCancel(_invitationCts);
            }, null, TimeSpan.FromMinutes(2), Timeout.InfiniteTimeSpan);
        }
        _revocationTimer = new System.Threading.Timer(
            _ => PollRevocations(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        _run = RunAsync();
        if (Transport == "LAN")
        {
            if (_allowPairing && _pairingCode is { Length: 6 } && _invitationCts is not null)
                TrackHandler(RunRelayHostAsync(_pairingCode, _invitationCts.Token));
            foreach (var device in _store.Devices)
                StartRelayResumeHost(device.DeviceId);
        }
    }
    public void CancelInvitation()
    {
        Interlocked.Exchange(ref _consumed, 1);
        _expiry?.Change(Timeout.Infinite, Timeout.Infinite);
        TryCancel(_invitationCts);
    }
    public void Publish(NLControlSnapshot snapshot)
    {
        Channel<NLControlReply>? outgoing = null;
        CancellationTokenSource? sessionCts = null;
        IDisposable? transport = null;
        lock (_sessionGate)
        {
            if (_authorized && _outgoing is { } channel &&
                !channel.Writer.TryWrite(new(1, 0, true, "Estado actualizado.", snapshot)))
            {
                outgoing = channel;
                sessionCts = _sessionCts;
                transport = _sessionTransport;
            }
        }
        if (outgoing is not null)
        {
            outgoing.Writer.TryComplete();
            TryCancel(sessionCts);
            TryDispose(transport);
        }
    }
    private void TrackHandler(Task handler)
    {
        _handlers[handler] = 0;
        _ = handler.ContinueWith(static (task, state) =>
        {
            var handlers = (ConcurrentDictionary<Task, byte>)state!;
            handlers.TryRemove(task, out _);
        }, _handlers, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
    private void StartRelayResumeHost(string deviceId)
    {
        if (Volatile.Read(ref _disposed) != 0 || _stop.IsCancellationRequested) return;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        _deviceRelayCts.AddOrUpdate(
            deviceId,
            cts,
            (_, previous) =>
            {
                TryCancel(previous);
                return cts;
            });
        TrackHandler(RunRelayResumeHostOwnedAsync(deviceId, cts));
    }
    private async Task RunRelayResumeHostOwnedAsync(string deviceId, CancellationTokenSource cts)
    {
        try
        {
            await RunRelayResumeHostAsync(deviceId, cts.Token).ConfigureAwait(false);
        }
        finally
        {
            _deviceRelayCts.TryRemove(new KeyValuePair<string, CancellationTokenSource>(deviceId, cts));
            cts.Dispose();
        }
    }
    private void PollRevocations()
    {
        if (Volatile.Read(ref _disposed) != 0 || _stop.IsCancellationRequested) return;
        try
        {
            if (_allowPairing && !IsInvitationOpen)
                TryCancel(_invitationCts);
            foreach (KeyValuePair<string, CancellationTokenSource> entry in _deviceRelayCts)
            {
                if (!_store.Contains(entry.Key))
                    TryCancel(entry.Value);
            }
            Channel<NLControlReply>? revokedOutgoing = null;
            CancellationTokenSource? revokedSessionCts = null;
            IDisposable? revokedTransport = null;
            lock (_sessionGate)
            {
                if (_authorized && _sessionDeviceId is { } activeDeviceId && !_store.Contains(activeDeviceId))
                {
                    revokedOutgoing = _outgoing;
                    revokedSessionCts = _sessionCts;
                    revokedTransport = _sessionTransport;
                }
            }
            if (revokedOutgoing is not null)
            {
                revokedOutgoing.Writer.TryComplete();
                TryCancel(revokedSessionCts);
                TryDispose(revokedTransport);
            }
        }
        catch (ObjectDisposedException) { }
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
                NLControlLanPeerLease? lease = null;
                if (_peers is not null && !_peers.TryEnter(remote, out lease))
                {
                    client.Dispose();
                    continue;
                }
                if (!_handshakeSlots.Wait(0))
                {
                    lease?.Dispose();
                    client.Dispose();
                    continue;
                }
                TrackHandler(HandleClientAsync(client, remote, lease));
            }
        }
        catch (InvalidOperationException) when (_stop.IsCancellationRequested) { }
        catch (Exception ex) when (_stop.IsCancellationRequested &&
            ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
        finally
        {
            IsClosed = true;
            Channel<NLControlReply>? outgoing;
            CancellationTokenSource? sessionCts;
            IDisposable? transport;
            lock (_sessionGate)
            {
                _authorized = false;
                outgoing = _outgoing;
                sessionCts = _sessionCts;
                transport = _sessionTransport;
                _outgoing = null;
                _sessionCts = null;
                _sessionTransport = null;
                _sessionDeviceId = null;
                PeerHost = null;
            }
            outgoing?.Writer.TryComplete();
            TryCancel(sessionCts);
            TryDispose(transport);
            _listener.Stop();
            StatusChanged?.Invoke(this, $"Control {Transport} detenido.");
        }
    }
    private async Task HandleClientAsync(TcpClient client, IPAddress remote, NLControlLanPeerLease? lease)
    {
        bool authenticated = false;
        bool handshakeSlotReleased = false;
        void ReleaseHandshakeSlot()
        {
            if (handshakeSlotReleased) return;
            handshakeSlotReleased = true;
            _handshakeSlots.Release();
        }
        try
        {
            authenticated = await ServeAsync(client, ReleaseHandshakeSlot);
        }
        catch (Exception ex) when (ex is IOException or AuthenticationException or InvalidDataException or
            OperationCanceledException or SocketException or ObjectDisposedException or
            System.Text.Json.JsonException or ChannelClosedException) { }
        catch (Exception)
        {
            // A malformed client must never fault the listener or escape as an
            // unobserved task exception.
        }
        finally
        {
            if (_peers is not null)
            {
                if (authenticated) _peers.ReportSuccess(remote);
                else _peers.ReportFailure(remote);
            }
            lease?.Dispose();
            ReleaseHandshakeSlot();
            client.Dispose();
            if (authenticated && !IsAuthorized && !_stop.IsCancellationRequested)
                StatusChanged?.Invoke(this, $"{Transport} disponible para dispositivos de confianza.");
        }
    }
    private async Task<bool> ServeAsync(TcpClient client, Action releaseHandshakeSlot)
    {
        ConfigureLiveness(client);
        return await ServeStreamAsync(client.GetStream(), client, "LAN", releaseHandshakeSlot);
    }

    private Task RunRelayHostAsync(string code, CancellationToken ct) =>
        RunRelayRoomAsync(code, () => IsInvitationOpen, ct);

    private Task RunRelayResumeHostAsync(string deviceId, CancellationToken ct) =>
        RunRelayRoomAsync("resume-" + deviceId, () => _store.Contains(deviceId), ct);

    private static IPAddress CreateRelayPeerKey(string room)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("novora-relay-room:" + room));
        byte[] addr = new byte[16];
        addr[0] = 0x20;
        addr[1] = 0x01;
        addr[2] = 0x0d;
        addr[3] = 0xb8;
        Buffer.BlockCopy(hash, 0, addr, 4, 12);
        return new IPAddress(addr);
    }

    private async Task RunRelayRoomAsync(string room, Func<bool> shouldContinue, CancellationToken ct)
    {
        IPAddress relayPeerKey = CreateRelayPeerKey(room);
        string hostSecret = NLControlWebSocketStream.CreateHostSecret();
        while (!ct.IsCancellationRequested && !_stop.IsCancellationRequested && shouldContinue())
        {
            NLControlLanPeerLease? lease = null;
            if (_peers is not null && !_peers.TryEnter(relayPeerKey, out lease))
            {
                try { await Task.Delay(1000, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
                continue;
            }

            bool peerJoined = false;
            bool authenticated = false;
            bool handshakeSlotAcquired = false;
            bool handshakeSlotReleased = false;
            void ReleaseHandshakeSlot()
            {
                if (!handshakeSlotAcquired || handshakeSlotReleased) return;
                handshakeSlotReleased = true;
                _handshakeSlots.Release();
            }

            try
            {
                using var ws = new System.Net.WebSockets.ClientWebSocket();
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                ws.Options.SetRequestHeader(NLControlWebSocketStream.HostSecretHeaderName, hostSecret);
                await ws.ConnectAsync(
                    new Uri($"{NLControlWebSocketStream.DefaultRelayBaseUrl}/host?code={Uri.EscapeDataString(room)}"),
                    ct).ConfigureAwait(false);
                peerJoined = await NLControlWebSocketStream.WaitForPeerJoinedAsync(ws, ct, shouldContinue).ConfigureAwait(false);
                if (peerJoined && shouldContinue() && !_stop.IsCancellationRequested)
                {
                    if (_handshakeSlots.Wait(0))
                    {
                        handshakeSlotAcquired = true;
                        await using var stream = new NLControlWebSocketStream(ws);
                        authenticated = await ServeStreamAsync(stream, null, "Relay", ReleaseHandshakeSlot).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested || _stop.IsCancellationRequested) { break; }
            catch (Exception ex) when (ex is IOException or AuthenticationException or InvalidDataException or
                OperationCanceledException or SocketException or ObjectDisposedException or
                System.Net.WebSockets.WebSocketException or System.Text.Json.JsonException or ChannelClosedException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NLControlTrustServer] Unexpected relay loop exception: {ex}");
            }
            finally
            {
                if (peerJoined && _peers is not null)
                {
                    if (authenticated) _peers.ReportSuccess(relayPeerKey);
                    else _peers.ReportFailure(relayPeerKey);
                }
                lease?.Dispose();
                ReleaseHandshakeSlot();
                if (authenticated && !IsAuthorized && !_stop.IsCancellationRequested)
                    StatusChanged?.Invoke(this, $"{Transport} disponible para dispositivos de confianza.");
            }

            if (!shouldContinue() || ct.IsCancellationRequested || _stop.IsCancellationRequested) break;
            try { await Task.Delay(1000, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task<bool> ServeStreamAsync(Stream rawStream, TcpClient? client, string? peerLabel, Action releaseHandshakeSlot)
    {
        using var tls = new SslStream(rawStream, false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(client is null ? RelayHandshakeTimeoutSeconds : HandshakeTimeoutSeconds));
        await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
        { ServerCertificate = _store.Certificate, EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 }, timeout.Token);
        var hello = await NLControlProtocol.ReadAsync<NLControlRequest>(tls, timeout.Token);
        // The six-digit LAN code is never accepted over USB reverse: every app
        // on the phone appears as 127.0.0.1, so it cannot be rate-limited per app.
        bool pairedByLanCode = Transport == "LAN" && hello.Action == "pair.lan" && IsInvitationOpen &&
            hello.Code is { Length: 6 } && hello.Code.All(char.IsAsciiDigit) &&
            CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(hello.Code), Encoding.ASCII.GetBytes(_pairingCode));
        bool pairedByPinnedInvitation = hello.Action == "pair" && IsInvitationOpen &&
            hello.Code is { Length: 64 } && CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(Encoding.UTF8.GetBytes(hello.Code)),
                SHA256.HashData(Encoding.UTF8.GetBytes(_secret)));
        bool paired = pairedByLanCode || pairedByPinnedInvitation;
        bool resumed = hello.Action == "resume" && _store.Authenticate(hello.Value, hello.Code);
        if (hello.Version != 1 || hello.Id <= 0 || string.IsNullOrEmpty(hello.Action) || !(paired || resumed))
        { await NLControlProtocol.WriteAsync(tls, new NLControlReply(1, hello.Id, false, "Autorización rechazada. Prepara un enlace nuevo en PC."), timeout.Token); return false; }
        if (paired) CancelInvitation();
        string? deviceId = resumed ? hello.Value : null;
        bool enrollmentUsed = false;
        var channel = Channel.CreateBounded<NLControlReply>(32);
        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        IDisposable sessionTransport = (IDisposable?)client ?? rawStream;
        CancellationTokenSource? previousSessionCts;
        IDisposable? previousTransport;
        Channel<NLControlReply>? previousChannel;
        long sessionId;
        lock (_sessionGate)
        {
            previousChannel = _outgoing;
            previousSessionCts = _sessionCts;
            previousTransport = _sessionTransport;
            _outgoing = channel;
            _sessionCts = sessionCts;
            _sessionTransport = sessionTransport;
            _sessionDeviceId = deviceId;
            _authorized = true;
            sessionId = ++_sessionGeneration;
        }
        releaseHandshakeSlot();
        previousChannel?.Writer.TryComplete();
        TryCancel(previousSessionCts);
        TryDispose(previousTransport);
        PeerHost = client is not null ? (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() : peerLabel;
        StatusChanged?.Invoke(this, resumed ? $"Android de confianza conectado por {Transport}." : $"Android autorizado por {Transport}.");
        Task writer = WriteAsync(sessionTransport, sessionCts, tls, channel);
        bool registered = true;
        try
        {
            NLControlReply initialReply = await InvokeHandlerAsync(
                _handler, hello with { Action = "pair", Code = null, Value = null }, sessionCts.Token);
            await channel.Writer.WriteAsync(initialReply, sessionCts.Token);
            long lastId = hello.Id;
            while (!sessionCts.IsCancellationRequested)
            {
                var request = await NLControlProtocol.ReadAsync<NLControlRequest>(tls, sessionCts.Token);
                if (request.Version != 1 || request.Id <= lastId || request.Code is not null || string.IsNullOrEmpty(request.Action) || request.Action.Length > 64) throw new InvalidDataException("Secuencia inválida.");
                lastId = request.Id;
                if (deviceId is not null && !_store.Contains(deviceId)) throw new AuthenticationException("Confianza revocada.");
                NLControlReply reply;
                if (request.Action == "trust.enroll")
                {
                    if (!paired || enrollmentUsed || _allowRemember?.Invoke() == false) reply = new(1, request.Id, false, "Recordar no está habilitado o requiere un enlace nuevo.");
                    else
                    {
                        try
                        {
                            var grant = _store.Enroll(request.Value ?? "");
                            deviceId = grant.Id; enrollmentUsed = true;
                            lock (_sessionGate)
                            {
                                if (_sessionGeneration == sessionId)
                                    _sessionDeviceId = grant.Id;
                            }
                            if (Transport == "LAN") StartRelayResumeHost(grant.Id);
                            reply = new(1, request.Id, true, "PC guardada como confiable.", TrustedPc: new(Environment.MachineName, _address.ToString(), Port, _store.Fingerprint, grant.Id, grant.Token, Transport));
                        }
                        catch (InvalidDataException ex) { reply = new(1, request.Id, false, ex.Message); }
                    }
                }
                else if (request.Action is "pair" or "pair.lan" or "resume" || request.Action.StartsWith("trust.", StringComparison.Ordinal)) reply = new(1, request.Id, false, "Acción de confianza no permitida.");
                else reply = await InvokeHandlerAsync(_handler, request, sessionCts.Token);
                await channel.Writer.WriteAsync(reply, sessionCts.Token);
            }
        }
        catch (Exception ex) when (ex is IOException or AuthenticationException or InvalidDataException or OperationCanceledException or SocketException or ObjectDisposedException or System.Text.Json.JsonException or ChannelClosedException) { }
        catch (Exception ex) when (registered && ex is not OutOfMemoryException) { }
        finally
        {
            bool current;
            lock (_sessionGate)
            {
                current = _sessionGeneration == sessionId;
                if (current)
                {
                    _authorized = false;
                    _sessionCts = null;
                    _sessionTransport = null;
                    _sessionDeviceId = null;
                    _outgoing = null;
                    PeerHost = null;
                }
            }
            channel.Writer.TryComplete();
            TryCancel(sessionCts);
            TryDispose(sessionTransport);
            try { await writer; } catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException or ChannelClosedException) { }
        }
        return registered;
    }
    private static async Task<NLControlReply> InvokeHandlerAsync(
        Func<NLControlRequest, Task<NLControlReply>> handler,
        NLControlRequest request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Task<NLControlReply> task = handler(request);
        if (task.IsCompleted) return await task.ConfigureAwait(false);
        try
        {
            return await task.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _ = task.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            throw;
        }
    }
    private static void TryCancel(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }
    private static void TryDispose(IDisposable? disposable)
    {
        if (disposable is null) return;
        try { disposable.Dispose(); }
        catch (ObjectDisposedException) { }
        catch { }
    }
    private static void ConfigureLiveness(TcpClient client)
    {
        client.NoDelay = true;
        try
        {
            client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 30);
            client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 10);
            client.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        }
        catch (Exception ex) when (ex is SocketException or PlatformNotSupportedException) { }
    }

    private async Task WriteAsync(IDisposable transport, CancellationTokenSource sessionCts, Stream stream, Channel<NLControlReply> channel)
    {
        try
        {
            await foreach (var reply in channel.Reader.ReadAllAsync(sessionCts.Token))
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(sessionCts.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await NLControlProtocol.WriteAsync(stream, reply, timeout.Token);
            }
        }
        finally
        {
            channel.Writer.TryComplete();
            TryCancel(sessionCts);
            TryDispose(transport);
        }
    }
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        if (_expiry is not null) await _expiry.DisposeAsync();
        if (_revocationTimer is not null) await _revocationTimer.DisposeAsync();
        TryCancel(_invitationCts);
        foreach (CancellationTokenSource cts in _deviceRelayCts.Values)
            TryCancel(cts);
        _stop.Cancel(); _listener.Stop();
        Channel<NLControlReply>? outgoing;
        CancellationTokenSource? sessionCts;
        IDisposable? transport;
        lock (_sessionGate)
        {
            _authorized = false;
            outgoing = _outgoing;
            sessionCts = _sessionCts;
            transport = _sessionTransport;
            _outgoing = null;
            _sessionCts = null;
            _sessionTransport = null;
            _sessionDeviceId = null;
            PeerHost = null;
        }
        outgoing?.Writer.TryComplete();
        TryCancel(sessionCts);
        TryDispose(transport);
        await _run;
        Task[] handlers = _handlers.Keys.ToArray();
        if (handlers.Length > 0)
        {
            try { await Task.WhenAll(handlers).WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or ObjectDisposedException) { }
        }
        TryDispose(_invitationCts);
        _stop.Dispose();
    }
}
