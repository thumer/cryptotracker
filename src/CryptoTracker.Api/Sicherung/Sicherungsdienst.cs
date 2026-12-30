using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using CryptoTracker.Application;
using CryptoTracker.Infrastructure;

namespace CryptoTracker.Api.Sicherung;

/// <summary>Einrichten der Sicherung und alles, was die NAS bekommt. Heraus geht nur Verschlüsseltes.</summary>
public sealed partial class Sicherungsdienst(ISicherungsquelle quelle, TimeProvider uhr)
{
    public const int Standardport = 5395;

    /// <summary>Daran erkennt das Einrichtungsskript der NAS einen Zugangsschlüssel.</summary>
    private const string Vorsilbe = "hbk_";

    public static readonly string Version = typeof(Sicherungsdienst).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unbekannt";

    private DateTimeOffset? _letzterAbzug;

    public Sicherungseinstellung Einstellung => quelle.Einstellung();

    public DateTimeOffset LetzteAenderung => quelle.LetzteAenderung();

    public Sicherungslage Lage => Sicherungsregel.Lage(Einstellung, LetzteAenderung, uhr.GetUtcNow());

    /// <returns>Warum es nicht geht; sonst <c>null</c>.</returns>
    public string? NimmSchluessel(string? pem)
    {
        try
        {
            using var rsa = Verschluesselung.LiesOeffentlich(pem ?? "");
            var neu = new Sicherungsschluessel(rsa.ExportSubjectPublicKeyInfoPem(), Verschluesselung.Kennung(rsa), uhr.GetUtcNow());
            quelle.Aendere(e => e with { Schluessel = neu });
            return null;
        }
        catch (Sicherungsfehler e)
        {
            return e.Message;
        }
    }

    /// <summary>Legt den Zugang für die NAS neu an; ein früherer gilt damit nicht mehr.</summary>
    /// <returns>Die fertigen Dateien für die NAS als ZIP. Nur darin steht der Zugangsschlüssel.</returns>
    public (byte[]? Dateien, string? Fehler) LegeZugangAn(string? adresse, int port)
    {
        adresse = adresse?.Trim() ?? "";
        // Die Adresse steht danach in einer Datei für die NAS; etwas anderes als ein Name oder eine IPv4-Adresse darf nicht hinein.
        if (!Rechnername().IsMatch(adresse))
            return (null, "Bitte die Adresse dieses Rechners im Heimnetz eingeben, zum Beispiel 192.168.0.10.");
        if (Einstellung.Schluessel is null)
            return (null, "Zuerst braucht es den Schlüssel, für den verschlüsselt wird.");

        var jetzt = uhr.GetUtcNow();
        var schluessel = Vorsilbe + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        using var zertifikat = Zertifikat(adresse, jetzt);
        var zugang = new Sicherungszugang(adresse, Pruefwert(schluessel), Convert.ToBase64String(zertifikat.Export(X509ContentType.Pkcs12)), jetzt);
        quelle.Aendere(e => e with { Zugang = zugang });
        return (NasDateien.Packe(adresse, port, schluessel, zertifikat.ExportCertificatePem()), null);
    }

    public void SperreZugang() => quelle.Aendere(e => e with { Zugang = null });

    public bool Gilt(string schluessel) => Einstellung.Zugang is { } z
        && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(z.Pruefwert), Encoding.ASCII.GetBytes(Pruefwert(schluessel)));

    /// <returns><c>null</c> ohne Schlüssel; dann geht nichts hinaus.</returns>
    public byte[]? Abzug()
    {
        if (Einstellung.Schluessel is not { } schluessel)
            return null;
        var zeit = uhr.GetUtcNow();
        using var rsa = Verschluesselung.LiesOeffentlich(schluessel.Oeffentlich);
        var datei = Verschluesselung.Verschluessle(Sicherungspaket.Packe(quelle.Abzug(), zeit, Version), rsa);
        _letzterAbzug = zeit;
        return datei;
    }

    /// <summary>Die NAS meldet, dass eine Sicherung vollständig bei ihr liegt.</summary>
    public bool Melde(string? satz, long bytes)
    {
        if (Einstellung.Schluessel is not { } schluessel || Wiederherstellung.Satzzeit(satz) is not { } satzzeit)
            return false;
        var jetzt = uhr.GetUtcNow();
        // Nach einem Neustart zwischen Abholen und Melden zählt der Beginn laut NAS; geht ihre Uhr vor, höchstens jetzt.
        var stand = _letzterAbzug ?? (satzzeit < jetzt ? satzzeit : jetzt);
        quelle.Aendere(e => e.Mit(new Sicherungslauf(jetzt, satz!, stand, bytes, schluessel.Kennung)));
        return true;
    }

    /// <summary>Unter welchen Adressen dieser Rechner im Heimnetz wohl erreichbar ist.</summary>
    public static IReadOnlyList<string> Adressen() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Select(n => n.GetIPProperties()).Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
        .SelectMany(p => p.UnicastAddresses).Select(a => a.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork)
        .Select(a => a.ToString()).Distinct().ToList();

    private static string Pruefwert(string schluessel) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(schluessel)));

    /// <summary>Eigenes Zertifikat: Die NAS bekommt es mit und vertraut nur ihm. Sonst sähe im Heimnetz jeder den Zugangsschlüssel.</summary>
    private static X509Certificate2 Zertifikat(string adresse, DateTimeOffset jetzt)
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var anfrage = new CertificateRequest("CN=Cryptotracker Sicherung", ec, HashAlgorithmName.SHA256);
        var namen = new SubjectAlternativeNameBuilder();
        if (IPAddress.TryParse(adresse, out var ip))
            namen.AddIpAddress(ip);
        else
            namen.AddDnsName(adresse);
        anfrage.CertificateExtensions.Add(namen.Build());
        anfrage.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        anfrage.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        anfrage.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        return anfrage.CreateSelfSigned(jetzt.AddDays(-1), jetzt.AddYears(10));
    }

    [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9.-]{0,251}[A-Za-z0-9])?\z")]
    private static partial Regex Rechnername();
}

/// <summary>Was auf die NAS gehört, fertig ausgefüllt.</summary>
internal static class NasDateien
{
    /// <summary>Das Abholprogramm ist dasselbe wie für die Buchhaltung, in einem eigenen Container mit eigenem Ordner.</summary>
    private const string Compose =
        """
        # Cryptotracker: holt jeden Tag die verschlüsselte Sicherung vom PC.
        # Anleitung: docs/SICHERUNG.md im Repository cryptotracker.
        services:
          ct-backup:
            image: ghcr.io/thumer/humer-buchhaltung-backup:latest
            container_name: ct-backup
            restart: unless-stopped
            user: "1024:100"
            environment:
              HB_URL: https://{ADRESSE}:{PORT}
              HB_TOKEN_FILE: /run/ct/token
              # Vertraut wird nur dem Zertifikat dieses einen PCs; den zweiten Ordner gibt es absichtlich nicht.
              SSL_CERT_FILE: /run/ct/zertifikat.pem
              SSL_CERT_DIR: /run/ct/keine
              HB_TIME: "20:00"
              TZ: Europe/Vienna
              HOME: /tmp
            volumes:
              - /volume2/Storage/Sicherungen/Cryptotracker:/backup
              - ./token:/run/ct/token:ro
              - ./zertifikat.pem:/run/ct/zertifikat.pem:ro
            logging:
              driver: json-file
              options:
                max-size: "1m"
                max-file: "3"

        """;

    internal static byte[] Packe(string adresse, int port, string schluessel, string zertifikat)
    {
        var strom = new MemoryStream();
        using (var zip = new ZipArchive(strom, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, inhalt) in new[]
                     {
                         ("docker-compose.yml", Compose.Replace("{ADRESSE}", adresse).Replace("{PORT}", port.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                         ("token", schluessel), ("zertifikat.pem", zertifikat + "\n")
                     })
            {
                using var ziel = zip.CreateEntry(name).Open();
                // Auf der NAS läuft Linux: Zeilenenden ohne \r.
                ziel.Write(Encoding.UTF8.GetBytes(inhalt.ReplaceLineEndings("\n")));
            }
        return strom.ToArray();
    }
}
