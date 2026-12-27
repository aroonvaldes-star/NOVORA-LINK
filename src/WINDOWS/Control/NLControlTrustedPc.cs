using System.IO;
using System.Net;
namespace NOVORA.Control;
public sealed record NLControlTrustedPc(string PcName, string Host, int Port, string Fingerprint, string DeviceId, string Token, string Transport = "LAN")
{
    public NLControlTrustedPc? AtDiscoveredLanAddress(IEnumerable<NLControlLanPeer> discovered)
    {
        if (Transport != "LAN") return null;
        NLControlLanPeer[] matches = discovered.Where(candidate =>
            string.Equals(candidate.Fingerprint, Fingerprint, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1) return null;
        matches[0].Validate();
        return this with { Host = matches[0].Host, Port = matches[0].Port };
    }

    public void Validate(bool allowLoopback = false)
    {
        if (string.IsNullOrWhiteSpace(PcName) || PcName.Length > 128 || Port is < 1 or > 65535 ||
            string.IsNullOrWhiteSpace(Host) ||
            Fingerprint is not { Length: 64 } || !Fingerprint.All(Uri.IsHexDigit) || Token is not { Length: 64 } || !Token.All(Uri.IsHexDigit) ||
            !Guid.TryParseExact(DeviceId, "N", out _)) throw new InvalidDataException("PC de confianza no válida.");
        if (Transport is not ("LAN" or "USB" or "REMOTE")) throw new InvalidDataException("Transporte no válido.");
        if (Transport == "USB" && (Host != "127.0.0.1" || Port != NLControlProtocol.Port)) throw new InvalidDataException("Destino USB no válido.");
        if (IPAddress.TryParse(Host, out var ip))
            NLControlLanInvitation.ValidateAddress(ip, allowLoopback || Transport == "USB", allowRemote: Transport == "REMOTE");
        else if (Transport == "REMOTE" && NLControlWebSocketStream.IsRelayHost(Host))
        { /* Valid NOVORA Relay endpoint. */ }
        else if (Transport != "REMOTE" || Uri.CheckHostName(Host) == UriHostNameType.Unknown)
            throw new InvalidDataException("PC de confianza no válida.");
    }
}
