using System.IO;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NOVORA.Control;

/// <summary>Adapts a binary ClientWebSocket into a duplex Stream so SslStream runs end-to-end TLS over the NOVORA Relay.</summary>
public sealed class NLControlWebSocketStream : Stream
{
    public const string DefaultRelayBaseUrl = "wss://novora-relay.aroonvaldes.workers.dev";
    public const string HostSecretHeaderName = "X-Novora-Host-Secret";
    public const string PeerJoinedControlMessage = "__NOVORA_PEER_JOINED__";
    private const int MaxControlTextBytes = 4096;
    private static readonly byte[] PeerJoinedBytes = Encoding.ASCII.GetBytes(PeerJoinedControlMessage);

    public static string CreateHostSecret() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static bool IsRelayHost(string? host) =>
        !string.IsNullOrWhiteSpace(host) &&
        host.StartsWith("wss://", StringComparison.OrdinalIgnoreCase) &&
        Uri.TryCreate(host, UriKind.Absolute, out Uri? uri) &&
        uri.Scheme == "wss";

    private static readonly TimeSpan RelayConnectTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RelayKeepAliveInterval = TimeSpan.FromSeconds(20);

    private enum TextControlResult
    {
        Ignored,
        PeerJoined,
        Closed,
        TooLarge
    }

    internal static async Task<bool> WaitForPeerJoinedAsync(
        WebSocket ws,
        CancellationToken ct,
        Func<bool>? shouldContinue = null)
    {
        byte[] probe = new byte[128];
        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open &&
               (shouldContinue is null || shouldContinue()))
        {
            ValueWebSocketReceiveResult res = await ws.ReceiveAsync(probe.AsMemory(), ct).ConfigureAwait(false);
            if (res.MessageType == WebSocketMessageType.Close) return false;
            if (res.MessageType == WebSocketMessageType.Text)
            {
                TextControlResult control = await ConsumeTextMessageAsync(ws, probe.AsMemory(), res, ct).ConfigureAwait(false);
                if (control == TextControlResult.PeerJoined) return true;
                if (control is TextControlResult.Closed or TextControlResult.TooLarge) return false;
                continue;
            }
            int drained = res.Count;
            while (!res.EndOfMessage)
            {
                if (drained > MaxControlTextBytes || ws.State != WebSocketState.Open) return false;
                res = await ws.ReceiveAsync(probe.AsMemory(), ct).ConfigureAwait(false);
                if (res.MessageType == WebSocketMessageType.Close) return false;
                drained += res.Count;
            }
        }
        return false;
    }

    private static async ValueTask<TextControlResult> ConsumeTextMessageAsync(
        WebSocket ws,
        Memory<byte> scratch,
        ValueWebSocketReceiveResult firstResult,
        CancellationToken ct)
    {
        byte[] assembled = new byte[PeerJoinedBytes.Length];
        int assembledLen = 0;
        int totalBytes = 0;

        void Append(ReadOnlySpan<byte> span)
        {
            int remaining = assembled.Length - assembledLen;
            if (remaining > 0 && span.Length > 0)
            {
                int copy = Math.Min(remaining, span.Length);
                span[..copy].CopyTo(assembled.AsSpan(assembledLen));
                assembledLen += copy;
            }
            totalBytes += span.Length;
        }

        Append(scratch.Span[..firstResult.Count]);
        ValueWebSocketReceiveResult current = firstResult;
        while (!current.EndOfMessage)
        {
            if (totalBytes > MaxControlTextBytes)
                return TextControlResult.TooLarge;
            if (ws.State != WebSocketState.Open)
                return TextControlResult.Closed;
            current = await ws.ReceiveAsync(scratch, ct).ConfigureAwait(false);
            if (current.MessageType == WebSocketMessageType.Close)
                return TextControlResult.Closed;
            Append(scratch.Span[..current.Count]);
        }

        if (totalBytes == PeerJoinedBytes.Length && assembled.AsSpan().SequenceEqual(PeerJoinedBytes))
            return TextControlResult.PeerJoined;
        return TextControlResult.Ignored;
    }

    public static async Task<NLControlWebSocketStream> ConnectPeerAsync(string baseUrl, string room, CancellationToken ct)
    {
        var uri = new Uri($"{baseUrl.TrimEnd('/')}/peer?code={Uri.EscapeDataString(room)}");
        var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = RelayKeepAliveInterval;
        if (uri.IsLoopback) ws.Options.Proxy = null;
        try
        {
            await ws.ConnectAsync(uri, ct).ConfigureAwait(false);
            return new NLControlWebSocketStream(ws);
        }
        catch
        {
            ws.Dispose();
            throw;
        }
    }

    public static async Task<string> BridgeLinkOfferToRelayAsync(string offerJson, CancellationToken ct, string? relayBaseUrl = null)
    {
        var root = JsonNode.Parse(offerJson)?.AsObject();
        if (root is null) return offerJson;
        string host = root["Host"]?.GetValue<string>() ?? "127.0.0.1";
        int port = root["Port"]?.GetValue<int>() ?? 0;
        string token = root["Token"]?.GetValue<string>() ?? "";
        if (port <= 0 || token.Length < 16) return offerJson;
        string baseUrl = string.IsNullOrWhiteSpace(relayBaseUrl) ? DefaultRelayBaseUrl : relayBaseUrl.TrimEnd('/');
        string room = "le-" + token[..Math.Min(24, token.Length)];
        ClientWebSocket ws = await OpenRelayHostAsync(baseUrl, room, ct).ConfigureAwait(false);
        _ = PumpRelayToLocalTcpAsync(ws, host, port, ct);
        root["Host"] = baseUrl;
        return root.ToJsonString();
    }

    public static async Task<string> BridgeVeOfferToRelayAsync(string offerJson, CancellationToken ct, string? relayBaseUrl = null)
    {
        var root = JsonNode.Parse(offerJson)?.AsObject();
        if (root is null) return offerJson;
        string host = root["Host"]?.GetValue<string>() ?? "127.0.0.1";
        string sessionId = root["SessionId"]?.GetValue<string>() ?? "";
        if (sessionId.Length < 8) return offerJson;
        string baseUrl = string.IsNullOrWhiteSpace(relayBaseUrl) ? DefaultRelayBaseUrl : relayBaseUrl.TrimEnd('/');
        string sid = sessionId[..Math.Min(24, sessionId.Length)];

        var channels = new List<(string Key, string Room, int Port, bool Optional)>();
        foreach (string key in new[] { "Video", "Control", "Audio", "Files" })
        {
            if (root[key] is JsonObject ep &&
                ep["Port"]?.GetValue<int>() is int port && port > 0 &&
                ep["Channel"]?.GetValue<string>() is string ch && !string.IsNullOrEmpty(ch))
            {
                channels.Add((key, $"ve-{ch.ToLowerInvariant()}-{sid}", port, key == "Files"));
            }
        }
        if (channels.Count == 0) return offerJson;

        var opened = new List<(ClientWebSocket Socket, int Port)>();
        Task<(string Key, int Port, bool Optional, ClientWebSocket? Socket, Exception? Error)>[] tasks =
            channels.Select(async item =>
            {
                try
                {
                    ClientWebSocket socket = await OpenRelayHostAsync(baseUrl, item.Room, ct).ConfigureAwait(false);
                    return (item.Key, item.Port, item.Optional, (ClientWebSocket?)socket, (Exception?)null);
                }
                catch (Exception ex) when (item.Optional && !ct.IsCancellationRequested)
                {
                    return (item.Key, item.Port, item.Optional, (ClientWebSocket?)null, (Exception?)ex);
                }
            }).ToArray();

        try
        {
            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            foreach (var result in results)
            {
                if (result.Socket is not null)
                    opened.Add((result.Socket, result.Port));
                else if (result.Optional)
                    root.Remove(result.Key);
            }
        }
        catch
        {
            foreach (var task in tasks)
            {
                if (task.IsCompletedSuccessfully)
                    task.Result.Socket?.Dispose();
            }
            foreach (var item in opened) item.Socket.Dispose();
            throw;
        }

        foreach (var item in opened)
            _ = PumpRelayToLocalTcpAsync(item.Socket, host, item.Port, ct);

        root["Host"] = baseUrl;
        return root.ToJsonString();
    }

    public static async Task BridgeRelayToLocalTcpAsync(string room, string localHost, int localPort, CancellationToken ct, string? relayBaseUrl = null)
    {
        string baseUrl = string.IsNullOrWhiteSpace(relayBaseUrl) ? DefaultRelayBaseUrl : relayBaseUrl.TrimEnd('/');
        ClientWebSocket ws;
        try
        {
            ws = await OpenRelayHostAsync(baseUrl, room, ct).ConfigureAwait(false);
        }
        catch
        {
            return;
        }
        await PumpRelayToLocalTcpAsync(ws, localHost, localPort, ct).ConfigureAwait(false);
    }

    private static async Task<ClientWebSocket> OpenRelayHostAsync(string baseUrl, string room, CancellationToken ct)
    {
        var uri = new Uri($"{baseUrl.TrimEnd('/')}/host?code={Uri.EscapeDataString(room)}");
        var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = RelayKeepAliveInterval;
        ws.Options.SetRequestHeader(HostSecretHeaderName, CreateHostSecret());
        if (uri.IsLoopback) ws.Options.Proxy = null;
        try
        {
            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connectTimeout.CancelAfter(RelayConnectTimeout);
            await ws.ConnectAsync(uri, connectTimeout.Token).ConfigureAwait(false);
            return ws;
        }
        catch
        {
            ws.Dispose();
            throw;
        }
    }

    private static async Task PumpRelayToLocalTcpAsync(ClientWebSocket ws, string localHost, int localPort, CancellationToken ct)
    {
        try
        {
            if (!await WaitForPeerJoinedAsync(ws, ct).ConfigureAwait(false))
                return;

            await using var wsStream = new NLControlWebSocketStream(ws);
            ws = null!;
            using var tcp = new TcpClient { NoDelay = true };
            await tcp.ConnectAsync(localHost, localPort, ct).ConfigureAwait(false);
            using NetworkStream tcpStream = tcp.GetStream();
            using var pumpCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Task wsToTcp = wsStream.CopyToAsync(tcpStream, pumpCts.Token);
            Task tcpToWs = tcpStream.CopyToAsync(wsStream, pumpCts.Token);
            await Task.WhenAny(wsToTcp, tcpToWs).ConfigureAwait(false);
            pumpCts.Cancel();
            try { tcp.Close(); } catch { }
            try { await wsStream.DisposeAsync().ConfigureAwait(false); } catch { }
            try { await Task.WhenAll(wsToTcp, tcpToWs).ConfigureAwait(false); } catch { }
        }
        catch { }
        finally
        {
            ws?.Dispose();
        }
    }

    private readonly WebSocket _socket;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly byte[] _recvBuffer = new byte[65536];
    private int _recvOffset;
    private int _recvCount;
    private int _disposed;
    private int _socketDisposed;

    public NLControlWebSocketStream(WebSocket socket) => _socket = socket;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

    public override void Write(byte[] buffer, int offset, int count) =>
        WriteAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0) return 0;
        while (_recvOffset >= _recvCount)
        {
            if (Volatile.Read(ref _disposed) != 0 || _socket.State != WebSocketState.Open) return 0;
            ValueWebSocketReceiveResult result;
            try
            {
                result = await _socket.ReceiveAsync(_recvBuffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            }
            catch (ObjectDisposedException) when (Volatile.Read(ref _disposed) != 0)
            {
                return 0;
            }
            if (result.MessageType == WebSocketMessageType.Close) return 0;
            if (result.MessageType == WebSocketMessageType.Text)
            {
                TextControlResult control;
                try
                {
                    control = await ConsumeTextMessageAsync(_socket, _recvBuffer.AsMemory(), result, cancellationToken).ConfigureAwait(false);
                }
                catch (ObjectDisposedException) when (Volatile.Read(ref _disposed) != 0)
                {
                    return 0;
                }
                if (control is TextControlResult.PeerJoined or TextControlResult.Closed)
                    return 0;
                if (control == TextControlResult.TooLarge)
                {
                    Dispose();
                    throw new InvalidDataException("Mensaje de control WebSocket excede el límite permitido.");
                }
                continue;
            }
            if (result.Count > 0)
            {
                _recvOffset = 0;
                _recvCount = result.Count;
                break;
            }
        }
        int copy = Math.Min(buffer.Length, _recvCount - _recvOffset);
        _recvBuffer.AsSpan(_recvOffset, copy).CopyTo(buffer.Span);
        _recvOffset += copy;
        return copy;
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0) return;
        if (Volatile.Read(ref _disposed) != 0)
            throw new IOException("El flujo WebSocket está cerrado.");
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) != 0 || _socket.State != WebSocketState.Open)
                throw new IOException("El flujo WebSocket está cerrado.");
            await _socket.SendAsync(buffer, WebSocketMessageType.Binary, true, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
            if (Volatile.Read(ref _disposed) != 0)
                TryDisposeSocketWhenIdle();
        }
    }

    private void TryDisposeSocketWhenIdle()
    {
        if (Volatile.Read(ref _socketDisposed) != 0) return;
        if (!_writeLock.Wait(0)) return;
        try
        {
            if (Interlocked.Exchange(ref _socketDisposed, 1) == 0)
            {
                try { _socket.Dispose(); } catch { }
            }
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            try { _socket.Abort(); } catch { }
        }
        if (Volatile.Read(ref _socketDisposed) == 0)
        {
            bool acquired = false;
            try
            {
                acquired = await _writeLock.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                if (acquired && Interlocked.Exchange(ref _socketDisposed, 1) == 0)
                {
                    try { _socket.Dispose(); } catch { }
                }
            }
            finally
            {
                if (acquired) _writeLock.Release();
            }
        }
        GC.SuppressFinalize(this);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                try { _socket.Abort(); } catch { }
            }
            TryDisposeSocketWhenIdle();
        }
        base.Dispose(disposing);
    }
}
