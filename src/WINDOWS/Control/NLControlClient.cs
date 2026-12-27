using System.Collections.Concurrent;
using System.IO;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Net;
using System.Net.Sockets;

namespace NOVORA.Control;

public sealed class NLControlClient : IAsyncDisposable
{
    private readonly TcpClient _socket = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _send = new(1, 1);
    private readonly ConcurrentDictionary<long, TaskCompletionSource<NLControlReply>> _pending = new();
    private Stream? _transport;
    private Stream? _stream;
    private long _nextId;
    private Task _reader = Task.CompletedTask;
    public string? DetectedFingerprint { get; private set; }
    public event EventHandler<NLControlSnapshot>? StateChanged;
    public event EventHandler<string>? Disconnected;

    public async Task<NLControlReply> ConnectLanAsync(NLControlLanInvitation invitation, bool allowLoopback = false)
    {
        invitation.Validate(allowLoopback);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await _socket.ConnectAsync(IPAddress.Parse(invitation.Host), invitation.Port, deadline.Token);
            _socket.NoDelay = true;
            ConfigureLiveness();
            Stream transportStream = _socket.GetStream();
            _transport = transportStream;
            byte[] expectedFingerprint = Convert.FromHexString(invitation.Fingerprint);
            DetectedFingerprint = null;
            var tls = new SslStream(transportStream, false, (_, certificate, _, _) =>
            {
                if (certificate is null) return false;
                byte[] actual = SHA256.HashData(certificate.GetRawCertData());
                if (!CryptographicOperations.FixedTimeEquals(actual, expectedFingerprint)) return false;
                DetectedFingerprint = Convert.ToHexString(actual);
                return true;
            });
            _stream = tls;
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            { TargetHost = "NOVORA", EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 }, deadline.Token);
            if (string.IsNullOrEmpty(DetectedFingerprint))
                throw new AuthenticationException("No se pudo verificar la huella digital TLS de la PC.");
            // Pin validation completed before transmitting the secret.
            _reader = ReadLoopAsync();
            var reply = await SendAsync("pair", code: invitation.Secret);
            VerifyReplyFingerprint(reply, DetectedFingerprint);
            return reply;
        }
        catch
        {
            await CleanupFailedConnectAsync();
            throw;
        }
    }

    public async Task<NLControlReply> ConnectLanAsync(
        NLControlLanPeer peer, string pairingCode, bool allowLoopback = false)
    {
        peer.Validate(allowLoopback);
        if (pairingCode is not { Length: 6 } || !pairingCode.All(char.IsAsciiDigit))
            throw new InvalidDataException("El código LAN debe contener seis dígitos.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(peer.IsRemote ? 15 : 10));
        try
        {
            Stream transportStream;
            if (peer.IsRemote && NLControlWebSocketStream.IsRelayHost(peer.Host))
            {
                transportStream = await NLControlWebSocketStream.ConnectPeerAsync(peer.Host, pairingCode, deadline.Token);
            }
            else
            {
                await _socket.ConnectAsync(peer.Host, peer.Port, deadline.Token);
                _socket.NoDelay = true;
                ConfigureLiveness();
                transportStream = _socket.GetStream();
            }
            _transport = transportStream;
            byte[]? expectedFingerprint = string.IsNullOrWhiteSpace(peer.Fingerprint)
                ? null
                : Convert.FromHexString(peer.Fingerprint.Trim());
            if (expectedFingerprint is null && !peer.IsRemote)
                throw new AuthenticationException("Se requiere la huella digital de la PC para conectar en LAN.");
            DetectedFingerprint = null;
            string? negotiatedFingerprint = null;
            var tls = new SslStream(transportStream, false, (_, certificate, _, _) =>
            {
                if (certificate is null) return false;
                byte[] actual = SHA256.HashData(certificate.GetRawCertData());
                if (expectedFingerprint is not null)
                {
                    if (!CryptographicOperations.FixedTimeEquals(actual, expectedFingerprint))
                        return false;
                }
                else if (!peer.IsRemote)
                {
                    return false;
                }
                string actualHex = Convert.ToHexString(actual);
                negotiatedFingerprint = actualHex;
                DetectedFingerprint = actualHex;
                return true;
            });
            _stream = tls;
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            { TargetHost = "NOVORA", EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 }, deadline.Token);
            if (string.IsNullOrEmpty(negotiatedFingerprint))
                throw new AuthenticationException("No se pudo verificar la huella digital TLS de la PC.");
            if (expectedFingerprint is not null &&
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(negotiatedFingerprint), expectedFingerprint))
                throw new AuthenticationException("La huella digital TLS de la PC no coincide.");
            // Discovery is not trusted; the UI requires explicit comparison with the PC fingerprint
            // before this pinned TLS channel is allowed to carry the one-time code.
            _reader = ReadLoopAsync();
            var reply = await SendAsync("pair.lan", code: pairingCode);
            VerifyReplyFingerprint(reply, negotiatedFingerprint);
            return reply;
        }
        catch
        {
            await CleanupFailedConnectAsync();
            throw;
        }
    }

    public async Task<NLControlReply> ConnectTrustedAsync(NLControlTrustedPc pc, bool allowLoopback = false)
    {
        pc.Validate(allowLoopback);
        bool isRelay = pc.Transport == "REMOTE" && NLControlWebSocketStream.IsRelayHost(pc.Host);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(pc.Transport == "REMOTE" ? 15 : 10));
        try
        {
            Stream transportStream;
            if (isRelay)
            {
                transportStream = await NLControlWebSocketStream.ConnectPeerAsync(
                    pc.Host, "resume-" + pc.DeviceId, deadline.Token);
            }
            else
            {
                await _socket.ConnectAsync(pc.Host, pc.Port, deadline.Token);
                _socket.NoDelay = true;
                ConfigureLiveness();
                transportStream = _socket.GetStream();
            }
            _transport = transportStream;
            byte[] expectedFingerprint = Convert.FromHexString(pc.Fingerprint);
            DetectedFingerprint = null;
            var tls = new SslStream(transportStream, false, (_, certificate, _, _) =>
            {
                if (certificate is null) return false;
                byte[] actual = SHA256.HashData(certificate.GetRawCertData());
                if (!CryptographicOperations.FixedTimeEquals(actual, expectedFingerprint)) return false;
                DetectedFingerprint = Convert.ToHexString(actual);
                return true;
            });
            _stream = tls;
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            { TargetHost = "NOVORA", EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 }, deadline.Token);
            if (string.IsNullOrEmpty(DetectedFingerprint))
                throw new AuthenticationException("No se pudo verificar la huella digital TLS de la PC.");
            _reader = ReadLoopAsync();
            var reply = await SendAsync("resume", value: pc.DeviceId, code: pc.Token);
            VerifyReplyFingerprint(reply, DetectedFingerprint);
            if (!reply.Success) throw new AuthenticationException("La PC rechazó la confianza guardada. Vincula de nuevo mediante código LAN.");
            return reply;
        }
        catch
        {
            await CleanupFailedConnectAsync();
            throw;
        }
    }

    private void ConfigureLiveness()
    {
        // Kernel probes detect an otherwise idle broken link; no application polling or command replay.
        _socket.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        try
        {
            _socket.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 30);
            _socket.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 10);
            _socket.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        }
        catch (Exception ex) when (ex is SocketException or PlatformNotSupportedException)
        { /* Fall back to OS keepalive defaults; a command still has its own deadline. */ }
    }

    public async Task<NLControlReply> SendAsync(string action, string? value = null, long revision = -1, string? code = null)
    {
        await _send.WaitAsync(_stop.Token);
        try
        {
            long id = Interlocked.Increment(ref _nextId);
            var source = new TaskCompletionSource<NLControlReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = source;
            NLControlReply reply;
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                using var writeStop = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, deadline.Token);
                await NLControlProtocol.WriteAsync(_stream ?? throw new InvalidOperationException("Sin conexión."),
                    new NLControlRequest(NLControlProtocol.Version, id, action, value, revision, code), writeStop.Token);
                // The reader completes pending replies or errors. EOF must not race a reply already
                // received through a linked cancellation token and erase its confirmed result.
                reply = await source.Task.WaitAsync(deadline.Token);
            }
            catch
            {
                // A peer may reply and close while the write continuation is still finishing.
                if (source.Task.IsCompletedSuccessfully)
                {
                    reply = source.Task.Result;
                }
                else
                {
                    // A timed-out mutation has an unknown outcome. Close and require a fresh state; never retry it automatically.
                    _stop.Cancel();
                    CloseTransport();
                    throw;
                }
            }
            finally { _pending.TryRemove(id, out _); }

            if (DetectedFingerprint is { } pinned && reply.TrustedPc is not null)
            {
                try
                {
                    VerifyReplyFingerprint(reply, pinned);
                }
                catch
                {
                    _stop.Cancel();
                    CloseTransport();
                    throw;
                }
            }
            return reply;
        }
        finally { _send.Release(); }
    }

    private static void VerifyReplyFingerprint(NLControlReply reply, string negotiatedFingerprint)
    {
        string? claimed = reply.TrustedPc?.Fingerprint;
        if (string.IsNullOrWhiteSpace(claimed)) return;
        string trimmed = claimed.Trim();
        if (trimmed.Length != 64 || !trimmed.All(Uri.IsHexDigit) ||
            !CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(trimmed),
                Convert.FromHexString(negotiatedFingerprint)))
        {
            throw new AuthenticationException("La huella digital devuelta por la PC no coincide con el certificado TLS.");
        }
    }

    private void CloseTransport()
    {
        try { _socket.Dispose(); } catch { }
        Stream? transport = Interlocked.Exchange(ref _transport, null);
        try { transport?.Dispose(); } catch { }
    }

    private async Task CleanupFailedConnectAsync()
    {
        _stop.Cancel();
        CloseTransport();
        try { await _reader; } catch { }
        Stream? stream = Interlocked.Exchange(ref _stream, null);
        if (stream is not null)
        {
            try { await stream.DisposeAsync(); } catch { }
        }
    }

    private async Task ReadLoopAsync()
    {
        string message = "Desconectado. Prepara un nuevo enlace en NOVORA PC.";
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var reply = await NLControlProtocol.ReadAsync<NLControlReply>(_stream ?? throw new InvalidOperationException("Sin conexión."), _stop.Token);
                if (reply.Version != NLControlProtocol.Version) throw new InvalidDataException("PC incompatible.");
                if (reply.Snapshot is not null) StateChanged?.Invoke(this, reply.Snapshot);
                if (reply.Id > 0 && _pending.TryGetValue(reply.Id, out var source)) source.TrySetResult(reply);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or SocketException or OperationCanceledException or ObjectDisposedException or System.Text.Json.JsonException)
        { if (!_stop.IsCancellationRequested) message = "Se perdió el enlace. Revisa NOVORA PC."; }
        finally
        {
            _stop.Cancel();
            CloseTransport();
            foreach (var pending in _pending.Values) pending.TrySetException(new IOException(message));
            Disconnected?.Invoke(this, message);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        CloseTransport();
        try { await _reader; } catch { }
        Stream? stream = Interlocked.Exchange(ref _stream, null);
        if (stream is not null)
        {
            try { await stream.DisposeAsync(); } catch { }
        }
        // Synchronization primitives stay valid for in-flight request finally blocks.
    }
}
