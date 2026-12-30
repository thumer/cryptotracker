using System.Security.Cryptography;
using System.Text;

namespace CryptoTracker.Infrastructure.Import;

/// <summary>
/// Verschlüsselt den geheimen Teil eines Schlüssels mit der Windows-Anmeldung. Auf einem anderen Rechner oder unter einem
/// anderen Benutzer ist er wertlos. Ohne Windows gilt er nur bis zum Neustart der Anwendung.
/// </summary>
public static class Geheimnisschutz
{
    private static readonly byte[] BisNeustart = RandomNumberGenerator.GetBytes(32);

    public static string Schuetze(string geheimnis)
    {
        var klar = Encoding.UTF8.GetBytes(geheimnis);
        if (OperatingSystem.IsWindows())
            return Convert.ToBase64String(ProtectedData.Protect(klar, null, DataProtectionScope.CurrentUser));
        var nonce = RandomNumberGenerator.GetBytes(12);
        var (geheim, marke) = (new byte[klar.Length], new byte[16]);
        using var aes = new AesGcm(BisNeustart, 16);
        aes.Encrypt(nonce, klar, geheim, marke);
        return Convert.ToBase64String([.. nonce, .. marke, .. geheim]);
    }

    /// <returns><c>null</c>, wenn es sich hier nicht mehr öffnen lässt.</returns>
    public static string? Oeffne(string geschuetzt)
    {
        try
        {
            var alles = Convert.FromBase64String(geschuetzt);
            if (OperatingSystem.IsWindows())
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(alles, null, DataProtectionScope.CurrentUser));
            var klar = new byte[alles.Length - 28];
            using var aes = new AesGcm(BisNeustart, 16);
            aes.Decrypt(alles.AsSpan(0, 12), alles.AsSpan(28), alles.AsSpan(12, 16), klar);
            return Encoding.UTF8.GetString(klar);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException or OverflowException)
        {
            return null;
        }
    }
}
