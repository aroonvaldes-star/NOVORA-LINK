using System.IO;
using System.Net;
using System.Security.Cryptography;

namespace NOVORA.Control;

public enum NLControlVeLanChannel { Video, Audio, Control, Files }

public sealed record NLControlVeLanEndpoint(int Port, string Token, string Channel)
{
    internal void Validate(NLControlVeLanChannel expected)
    {
        if (Port is < 1 or > 65535 || Token is not { Length: 64 } || !Token.All(Uri.IsHexDigit) ||
            Channel != expected.ToString().ToUpperInvariant())
            throw new InvalidDataException("Canal VE LAN no válido.");
    }
}

public sealed record NLControlVeLanOffer(
    int Version,
    string SessionId,
    string Host,
    string Fingerprint,
    long ExpiresUnix,
    NLControlVeLanEndpoint Video,
    NLControlVeLanEndpoint Control,
    NLControlVeLanEndpoint? Audio,
    int Bitrate,
    int MaxSize,
    int Fps,
    bool MuteDeviceAudio,
    NLControlVeLanEndpoint? Files = null, int FilesWireVersion = 1,
    long CaptureGeneration = 0, NLControlNetworkCapabilities? CaptureCapabilities = null,
    string AudioSource = NLControlAudioSource.Output)
{
    public const int OfferLifetimeSeconds = 120;
    // PC and Android clocks may differ even on the same Wi-Fi network; a phone 34 s behind rejected every offer at 5 s.
    private const int ClockSkewSeconds = 60;

    public void Validate(DateTimeOffset now, bool allowLoopback = false)
    {
        if (Version != NLControlProtocol.Version)
            throw new InvalidDataException("Oferta VE LAN: versión no válida.");
        if (SessionId is not { Length: >= 8 and <= 128 })
            throw new InvalidDataException("Oferta VE LAN: sesión no válida.");
        IPAddress? address = null;
        if (!NLControlWebSocketStream.IsRelayHost(Host) && !IPAddress.TryParse(Host, out address))
            throw new InvalidDataException("Oferta VE LAN: dirección no válida.");
        if (Fingerprint is not { Length: 64 } || !Fingerprint.All(Uri.IsHexDigit))
            throw new InvalidDataException("Oferta VE LAN: huella no válida.");
        if (ExpiresUnix <= now.ToUnixTimeSeconds() ||
            ExpiresUnix > now.AddSeconds(OfferLifetimeSeconds + ClockSkewSeconds).ToUnixTimeSeconds())
            throw new InvalidDataException("Oferta VE LAN: caducidad no válida.");
        if (Bitrate <= 0 || MaxSize <= 0 || Fps is < 1 or > 240)
            throw new InvalidDataException("Oferta VE LAN: perfil no válido.");
        // Zero explicitly disables FILES for this offer (for example once the
        // legacy v1 compatibility window has closed).
        if (FilesWireVersion is not (0 or 1 or 2) || CaptureGeneration < 0)
            throw new InvalidDataException("Oferta VE LAN: capacidad no válida.");
        if (!NLControlAudioSource.IsValid(AudioSource))
            throw new InvalidDataException("Oferta VE LAN: fuente de audio no válida.");

        if (address is not null)
            NLControlLanInvitation.ValidateAddress(address, allowLoopback);
        Video.Validate(NLControlVeLanChannel.Video);
        Control.Validate(NLControlVeLanChannel.Control);
        Audio?.Validate(NLControlVeLanChannel.Audio);
        Files?.Validate(NLControlVeLanChannel.Files);

        var endpoints = new List<NLControlVeLanEndpoint> { Video, Control };
        if (Audio is not null) endpoints.Add(Audio);
        if (Files is not null) endpoints.Add(Files);
        if (endpoints.Select(item => item.Port).Distinct().Count() != endpoints.Count ||
            endpoints.Select(item => item.Token).Distinct(StringComparer.OrdinalIgnoreCase).Count() != endpoints.Count)
            throw new InvalidDataException("Los canales VE LAN deben ser independientes.");
    }
}

public sealed record NLControlVeLanHello(int Version, string SessionId, string Channel, string Token)
{
    public void Validate(string expectedSessionId, NLControlVeLanEndpoint expectedEndpoint)
    {
        if (Version != NLControlProtocol.Version || SessionId != expectedSessionId ||
            Channel != expectedEndpoint.Channel || Token is not { Length: 64 } || !Token.All(Uri.IsHexDigit))
            throw new InvalidDataException("Autorización VE LAN no válida.");

        if (!CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(Token), Convert.FromHexString(expectedEndpoint.Token)))
            throw new InvalidDataException("Autorización VE LAN rechazada.");
    }
}
