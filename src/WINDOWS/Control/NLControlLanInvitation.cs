using System.IO;
using System.Net;
using System.Net.Sockets;

namespace NOVORA.Control;

public sealed record NLControlLanInvitation(int Version, string Host, int Port, string Fingerprint, string Secret, long ExpiresUnix)
{
    private const int MaximumClientClockSkewSeconds = 300;

    public void Validate(bool allowLoopback = false, bool allowRemote = false)
    {
        if (Version != 1 || Port is < 1 or > 65535 || !IPAddress.TryParse(Host, out var address))
            throw new InvalidDataException("Invitación no válida.");
        ValidateAddress(address, allowLoopback, allowRemote);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (ExpiresUnix <= now || ExpiresUnix > now + MaximumClientClockSkewSeconds || !IsHex(Fingerprint) || !IsHex(Secret))
            throw new InvalidDataException("Invitación vencida o incompleta.");
    }
    private static bool IsHex(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    public static void ValidateAddress(IPAddress address, bool allowLoopback = false, bool allowRemote = false)
    {
        byte[] b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            if (allowLoopback && IPAddress.IsLoopback(address)) return;
            bool isPrivate = b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
            bool isCgnat = b[0] == 100 && b[1] is >= 64 and <= 127;
            bool isUnicastRemote = b[0] != 0 && b[0] < 224 && !IPAddress.IsLoopback(address);
            if (isPrivate || (allowRemote && (isCgnat || isUnicastRemote))) return;
        }
        else if (allowRemote && address.AddressFamily == AddressFamily.InterNetworkV6 && !address.IsIPv6Multicast && !IPAddress.IsLoopback(address))
        {
            return;
        }
        throw new InvalidDataException(allowRemote
            ? "Ingresa una dirección IP o host válido."
            : "Selecciona una dirección IPv4 de la red local privada.");
    }
}
