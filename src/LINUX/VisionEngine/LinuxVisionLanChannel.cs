using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using NOVORA.Linux.Control;

namespace NOVORA.Linux.VisionEngine;

internal sealed class LinuxVisionLanChannel : IAsyncDisposable
{
    private const int MaxConcurrentHandshakes = 8;
    private const int MaxHandshakesPerPeer = 2;
    private const int MaxPeerFailures = 5;
    private const int MaxTrackedPeers = 256;

    private sealed class PeerState
    {
        public int Active;
        public int Failures;
        public long BlockedUntil;
        public long LastSeen;
    }

    private readonly IPAddress _address;
    private readonly X509Certificate2 _certificate;
    private readonly LinuxVisionLanChannelKind _kind;
    private readonly object _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<IPAddress, PeerState> _peers = new();
    private TcpListener? _listener;
    private TcpClient? _client;
    private SslStream? _stream;
    private LinuxVisionLanEndpoint? _endpoint;
    private string? _sessionId;
    private DateTimeOffset _expiresAt;
    private bool _accepting;
    private TaskCompletionSource? _acceptDone;
    private bool _disposed;

    public LinuxVisionLanChannel(
        IPAddress address,
        X509Certificate2 certificate,
        LinuxVisionLanChannelKind kind,
        bool allowLoopback = false)
    {
        _address = address ?? throw new ArgumentNullException(nameof(address));
        if (allowLoopback ? !IPAddress.IsLoopback(address) : !LinuxLanDiscovery.IsPrivateIpv4(address))
            throw new InvalidDataException("VisionEngine LAN requiere una dirección IPv4 privada.");
        _certificate = certificate ?? throw new ArgumentNullException(nameof(certificate));
        _kind = kind;
    }

    public LinuxVisionLanEndpoint Prepare(string sessionId, DateTimeOffset expiresAt)
    {
        if (sessionId is not { Length: >= 8 and <= 128 })
            throw new InvalidDataException("Sesión VE LAN no válida.");
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (expiresAt <= now || expiresAt > now.AddSeconds(LinuxVisionLanProtocol.OfferLifetimeSeconds))
            throw new InvalidDataException("Caducidad VE LAN no válida.");

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            StopCore();
            _listener = new TcpListener(_address, 0);
            _listener.Start(4);
            _sessionId = sessionId;
            _expiresAt = expiresAt;
            _endpoint = new LinuxVisionLanEndpoint(
                ((IPEndPoint)_listener.LocalEndpoint).Port,
                Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
                _kind.ToString().ToUpperInvariant());
            return _endpoint;
        }
    }

    public async Task<Stream> AcceptAsync(
        string sessionId,
        LinuxVisionLanEndpoint endpoint,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        TcpListener listener;
        TimeSpan remaining;
        TaskCompletionSource acceptDone;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            remaining = expiresAt - DateTimeOffset.UtcNow;
            if (_accepting || _listener is null || _endpoint != endpoint ||
                _sessionId != sessionId || _expiresAt != expiresAt ||
                remaining <= TimeSpan.Zero)
                throw new InvalidDataException("La oferta VE LAN ya no está activa.");
            listener = _listener;
            _accepting = true;
            acceptDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _acceptDone = acceptDone;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        deadline.CancelAfter(remaining);
        using var acceptCts = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        using var handshakeSlots = new SemaphoreSlim(MaxConcurrentHandshakes, MaxConcurrentHandshakes);
        var inFlight = new ConcurrentDictionary<Task, byte>();
        var winner = new TaskCompletionSource<SslStream>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            while (!acceptCts.IsCancellationRequested)
            {
                TcpClient candidate;
                try
                {
                    candidate = await listener.AcceptTcpClientAsync(acceptCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (acceptCts.IsCancellationRequested)
                {
                    break;
                }
                catch (ObjectDisposedException) when (acceptCts.IsCancellationRequested)
                {
                    break;
                }
                catch (SocketException) when (acceptCts.IsCancellationRequested)
                {
                    break;
                }

                IPAddress? remote = (candidate.Client.RemoteEndPoint as IPEndPoint)?.Address;
                if (remote is null || !TryEnterPeer(remote, out PeerState? peer) || peer is null)
                {
                    candidate.Dispose();
                    continue;
                }
                if (!handshakeSlots.Wait(0))
                {
                    ExitPeer(peer, authenticated: false, recordFailure: false);
                    candidate.Dispose();
                    continue;
                }

                Task handshake = HandleHandshakeAsync(
                    candidate, remote, peer, listener, sessionId, endpoint, winner, acceptCts, handshakeSlots);
                inFlight[handshake] = 0;
                _ = handshake.ContinueWith(static (task, state) =>
                {
                    ((ConcurrentDictionary<Task, byte>)state!).TryRemove(task, out _);
                }, inFlight, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }

            acceptCts.Cancel();
            Task[] remainingTasks = inFlight.Keys.ToArray();
            if (remainingTasks.Length > 0)
            {
                try { await Task.WhenAll(remainingTasks).ConfigureAwait(false); }
                catch { }
            }

            if (winner.Task.IsCompletedSuccessfully)
                return winner.Task.Result;

            ClearOffer(listener, endpoint);
            throw new OperationCanceledException("La oferta VE LAN venció.", deadline.Token);
        }
        catch (OperationCanceledException)
        {
            acceptCts.Cancel();
            Task[] remainingTasks = inFlight.Keys.ToArray();
            if (remainingTasks.Length > 0)
            {
                try { await Task.WhenAll(remainingTasks).ConfigureAwait(false); }
                catch { }
            }
            ClearOffer(listener, endpoint);
            throw;
        }
        finally
        {
            acceptCts.Cancel();
            Task[] remainingTasks = inFlight.Keys.ToArray();
            if (remainingTasks.Length > 0)
            {
                try { await Task.WhenAll(remainingTasks).ConfigureAwait(false); }
                catch { }
            }
            lock (_gate)
            {
                _accepting = false;
                if (ReferenceEquals(_acceptDone, acceptDone))
                    _acceptDone = null;
            }
            acceptDone.TrySetResult();
        }
    }

    private async Task HandleHandshakeAsync(
        TcpClient candidate,
        IPAddress remote,
        PeerState peer,
        TcpListener listener,
        string sessionId,
        LinuxVisionLanEndpoint endpoint,
        TaskCompletionSource<SslStream> winner,
        CancellationTokenSource acceptCts,
        SemaphoreSlim handshakeSlots)
    {
        SslStream? tls = null;
        TcpClient? ownedCandidate = candidate;
        bool authenticated = false;
        try
        {
            ownedCandidate.NoDelay = true;
            bool isLocalRelayBridge = remote.Equals(_address);
            tls = new SslStream(ownedCandidate.GetStream(), leaveInnerStreamOpen: false);
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(acceptCts.Token);
            attempt.CancelAfter(TimeSpan.FromSeconds(isLocalRelayBridge ? 15 : 4));
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = _certificate,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, attempt.Token).ConfigureAwait(false);
            LinuxVisionLanHello hello =
                await ControlProtocol.ReadAsync<LinuxVisionLanHello>(tls, attempt.Token).ConfigureAwait(false);
            hello.Validate(sessionId, endpoint);

            lock (_gate)
            {
                if (_listener != listener || _endpoint != endpoint || _disposed || !winner.TrySetResult(tls))
                    return;
                _client = ownedCandidate;
                _stream = tls;
                _listener.Stop();
                _listener = null;
                _endpoint = null;
                _sessionId = null;
                ownedCandidate = null;
                tls = null;
                authenticated = true;
            }
            try { acceptCts.Cancel(); } catch (ObjectDisposedException) { }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is AuthenticationException or InvalidDataException or
                                   IOException or SocketException or ObjectDisposedException or JsonException) { }
        finally
        {
            ExitPeer(peer, authenticated, recordFailure: !authenticated && !acceptCts.IsCancellationRequested);
            handshakeSlots.Release();
            tls?.Dispose();
            ownedCandidate?.Dispose();
        }
    }

    private bool TryEnterPeer(IPAddress address, out PeerState? state)
    {
        IPAddress key = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        long now = Environment.TickCount64;
        if (_peers.Count >= MaxTrackedPeers && !_peers.ContainsKey(key))
        {
            IPAddress? oldestKey = null;
            long oldestSeen = long.MaxValue;
            foreach (KeyValuePair<IPAddress, PeerState> pair in _peers)
            {
                lock (pair.Value)
                {
                    if (pair.Value.Active == 0 && pair.Value.LastSeen < oldestSeen)
                    {
                        oldestKey = pair.Key;
                        oldestSeen = pair.Value.LastSeen;
                    }
                }
            }
            if (oldestKey is not null)
                _peers.TryRemove(oldestKey, out _);
            if (_peers.Count >= MaxTrackedPeers && !_peers.ContainsKey(key))
            {
                state = null;
                return false;
            }
        }

        state = _peers.GetOrAdd(key, _ => new PeerState { LastSeen = now });
        int perPeerLimit = key.Equals(_address) ? MaxConcurrentHandshakes : MaxHandshakesPerPeer;
        lock (state)
        {
            now = Environment.TickCount64;
            if (state.BlockedUntil > now || state.Active >= perPeerLimit)
                return false;
            state.Active++;
            state.LastSeen = now;
            return true;
        }
    }

    private static void ExitPeer(PeerState state, bool authenticated, bool recordFailure)
    {
        lock (state)
        {
            if (state.Active > 0)
                state.Active--;
            state.LastSeen = Environment.TickCount64;
            if (authenticated)
            {
                state.Failures = 0;
                state.BlockedUntil = 0;
            }
            else if (recordFailure)
            {
                state.Failures++;
                if (state.Failures >= MaxPeerFailures)
                {
                    state.Failures = 0;
                    state.BlockedUntil = Environment.TickCount64 +
                        (long)TimeSpan.FromSeconds(30).TotalMilliseconds;
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task? acceptDone;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            acceptDone = _acceptDone?.Task;
            _stop.Cancel();
            StopCore();
        }
        if (acceptDone is not null)
        {
            try { await acceptDone.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (TimeoutException) { }
        }
        _stop.Dispose();
    }

    private void ClearOffer(TcpListener listener, LinuxVisionLanEndpoint endpoint)
    {
        lock (_gate)
        {
            if (_listener != listener || _endpoint != endpoint) return;
            _listener.Stop();
            _listener = null;
            _endpoint = null;
            _sessionId = null;
        }
    }

    private void StopCore()
    {
        _listener?.Stop();
        _stream?.Dispose();
        _client?.Dispose();
        _listener = null;
        _stream = null;
        _client = null;
        _endpoint = null;
        _sessionId = null;
    }
}
