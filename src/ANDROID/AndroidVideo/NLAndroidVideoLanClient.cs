using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using NOVORA.Control;

namespace NOVORA.AndroidVideo;

internal sealed record NLAndroidVideoLanStreams(Stream Video, Stream Control, Stream? Audio, Stream? Files) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        await DisposeOneAsync(Audio).ConfigureAwait(false);
        await DisposeOneAsync(Files).ConfigureAwait(false);
        await DisposeOneAsync(Control).ConfigureAwait(false);
        await DisposeOneAsync(Video).ConfigureAwait(false);
    }

    private static async ValueTask DisposeOneAsync(Stream? stream)
    {
        if (stream is null) return;
        try { await stream.DisposeAsync().ConfigureAwait(false); }
        catch { }
    }
}

/// <summary>Connects Android capture streams to a short-lived, certificate-pinned VE LAN offer.</summary>
internal sealed class NLAndroidVideoLanClient
{
    private readonly bool _allowLoopback;
    internal string? FilesConnectionError { get; private set; }

    internal NLAndroidVideoLanClient(bool allowLoopback = false) => _allowLoopback = allowLoopback;

    internal async Task<NLAndroidVideoLanStreams> ConnectAsync(
        NLControlVeLanOffer offer,
        bool connectFiles,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offer);
        offer.Validate(DateTimeOffset.UtcNow, _allowLoopback);
        FilesConnectionError = null;
        IPAddress? address = NLControlWebSocketStream.IsRelayHost(offer.Host) ? null : IPAddress.Parse(offer.Host);
        byte[] fingerprint = Convert.FromHexString(offer.Fingerprint);
        Stream? video = null;
        Stream? control = null;
        Stream? audio = null;
        Stream? files = null;
        try
        {
            video = await ConnectChannelAsync(
                address, fingerprint, offer, offer.Video, cancellationToken).ConfigureAwait(false);
            control = await ConnectChannelAsync(
                address, fingerprint, offer, offer.Control, cancellationToken).ConfigureAwait(false);
            if (offer.Audio is not null)
                audio = await ConnectChannelAsync(
                    address, fingerprint, offer, offer.Audio, cancellationToken).ConfigureAwait(false);
            if (connectFiles && offer.Files is not null)
            {
                using var filesDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                filesDeadline.CancelAfter(TimeSpan.FromSeconds(address is null ? 10 : 5));
                try
                {
                    files = await ConnectChannelAsync(
                        address, fingerprint, offer, offer.Files, filesDeadline.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                    ex is IOException or SocketException or System.Net.WebSockets.WebSocketException or AuthenticationException or OperationCanceledException)
                {
                    // Optional FILES remains absent. The mandatory pinned video/control streams stay live.
                    FilesConnectionError = ex.Message;
                }
            }
            return new NLAndroidVideoLanStreams(video, control, audio, files);
        }
        catch
        {
            await DisposeOneAsync(audio).ConfigureAwait(false);
            await DisposeOneAsync(files).ConfigureAwait(false);
            await DisposeOneAsync(control).ConfigureAwait(false);
            await DisposeOneAsync(video).ConfigureAwait(false);
            throw;
        }
    }

    // Video the kernel may hold outside the packet queue's age guard. Linux doubles SO_SNDBUF,
    // so 40 ms of bitrate here is ~80 ms in flight: enough for Wi-Fi bursts without hundreds
    // of ms of invisible backlog (the former fixed 512 KiB was ~400 ms at 20 Mbps).
    private const int MinimumVideoSendBufferBytes = 64 * 1024;
    private const int MaximumVideoSendBufferBytes = 256 * 1024;
    // 16 KiB (~85 ms at 48 kHz stereo PCM16, ~170 ms with Linux SO_SNDBUF doubling)
    // prevents kernel autotuning from queuing seconds of stale audio over Wi-Fi.
    private const int AudioSendBufferBytes = 16 * 1024;

    internal static int VideoSendBufferBytes(int bitrate) =>
        (int)Math.Clamp(Math.Max(0L, bitrate) / 200L,
            MinimumVideoSendBufferBytes, MaximumVideoSendBufferBytes);

    private static async Task<Stream> ConnectChannelAsync(
        IPAddress? address,
        byte[] expectedFingerprint,
        NLControlVeLanOffer offer,
        NLControlVeLanEndpoint endpoint,
        CancellationToken cancellationToken)
    {
        bool isRelay = address is null;
        TcpClient? socket = isRelay ? null : new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
        if (socket is not null)
        {
            if (ReferenceEquals(endpoint, offer.Video))
                socket.SendBufferSize = VideoSendBufferBytes(offer.Bitrate);
            else if (ReferenceEquals(endpoint, offer.Audio))
                socket.SendBufferSize = AudioSendBufferBytes;
        }
        SslStream? tls = null;
        Stream? rawStream = null;
        try
        {
            using var connectDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectDeadline.CancelAfter(TimeSpan.FromSeconds(isRelay ? 15 : 10));
            if (isRelay)
            {
                string sid = offer.SessionId[..Math.Min(24, offer.SessionId.Length)];
                string room = $"ve-{endpoint.Channel.ToLowerInvariant()}-{sid}";
                rawStream = await NLControlWebSocketStream.ConnectPeerAsync(offer.Host, room, connectDeadline.Token).ConfigureAwait(false);
            }
            else
            {
                try { await socket!.ConnectAsync(address!, endpoint.Port, connectDeadline.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new IOException($"La PC no aceptó la conexión VE LAN en {address}:{endpoint.Port} (canal {endpoint.Channel}). Revisa el firewall privado de Windows.");
                }
                rawStream = socket.GetStream();
            }
            tls = new SslStream(rawStream, leaveInnerStreamOpen: false,
                (_, certificate, _, _) => certificate is not null &&
                    CryptographicOperations.FixedTimeEquals(
                        SHA256.HashData(certificate.GetRawCertData()), expectedFingerprint));
            try
            {
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                {
                    TargetHost = "NOVORA",
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
                }, connectDeadline.Token).ConfigureAwait(false);
                await NLControlProtocol.WriteAsync(tls,
                    new NLControlVeLanHello(
                        offer.Version, offer.SessionId, endpoint.Channel, endpoint.Token),
                    connectDeadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new IOException($"Tiempo agotado durante el handshake TLS/hello VE LAN (canal {endpoint.Channel}).");
            }
            return tls;
        }
        catch
        {
            if (tls is not null) await tls.DisposeAsync().ConfigureAwait(false);
            else rawStream?.Dispose();
            socket?.Dispose();
            throw;
        }
    }

    private static async ValueTask DisposeOneAsync(Stream? stream)
    {
        if (stream is null) return;
        try { await stream.DisposeAsync().ConfigureAwait(false); }
        catch { }
    }
}
