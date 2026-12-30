using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using CryptoTracker.Api.Operations;
using CryptoTracker.Application;
using CryptoTracker.Infrastructure;

namespace CryptoTracker.Api.Sicherung;

/// <summary>Einrichten der Sicherung und alles, was die NAS bekommt. Heraus geht nur Verschlüsseltes.</summary>
public sealed class Sicherungsdienst(ISicherungsquelle quelle, TimeProvider uhr)
{
    /// <summary>Daran erkennt das Einrichtungsskript der NAS einen Zugangsschlüssel.</summary>
    private const string Vorsilbe = "hbk_";

    private DateTimeOffset? _letzterAbzug;

    public Sicherungseinstellung Einstellung => quelle.Einstellung();

    public DateTimeOffset LetzteAenderung => quelle.LetzteAenderung();

    public bool Leer => quelle.Leer;

    public Sicherungslage Lage => Leer ? Sicherungslage.NichtEingerichtet : Sicherungsregel.Lage(Einstellung, LetzteAenderung, uhr.GetUtcNow());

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
    /// <param name="adresse">Unter dieser Adresse erreicht die NAS die Anwendung.</param>
    /// <returns>Die fertigen Dateien für die NAS als ZIP. Nur darin steht der Zugangsschlüssel.</returns>
    public (byte[]? Dateien, string? Fehler) LegeZugangAn(Uri adresse)
    {
        if (Einstellung.Schluessel is null)
            return (null, "Zuerst braucht es den Schlüssel, für den verschlüsselt wird.");

        var schluessel = Vorsilbe + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        quelle.Aendere(e => e with { Zugang = new Sicherungszugang(Pruefwert(schluessel), uhr.GetUtcNow()) });
        return (NasDateien.Packe(adresse, schluessel), null);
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
        var datei = Verschluesselung.Verschluessle(Sicherungspaket.Packe(quelle.Abzug(), zeit, AppVersion.Current), rsa);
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

    /// <summary>Übernimmt ein entschlüsseltes Paket, solange es hier noch keine Daten gibt.</summary>
    /// <returns>Warum es nicht geht; sonst <c>null</c>.</returns>
    public string? SpieleEin(byte[] paket)
    {
        try
        {
            var dateien = Wiederherstellung.Pruefe(paket);
            quelle.SpieleEin(dateien);
            return null;
        }
        catch (Sicherungsfehler e)
        {
            return e.Message;
        }
    }

    private static string Pruefwert(string schluessel) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(schluessel)));
}

/// <summary>Was auf die NAS gehört, fertig ausgefüllt.</summary>
internal static class NasDateien
{
    /// <summary>Das Abholprogramm ist dasselbe wie für die Buchhaltung, in einem eigenen Container mit eigenem Ordner.</summary>
    private const string Compose =
        """
        # Cryptotracker: holt jeden Tag die verschlüsselte Sicherung.
        # Anleitung: docs/SICHERUNG.md im Repository cryptotracker.
        services:
          ct-backup:
            image: ghcr.io/thumer/humer-buchhaltung-backup:latest
            container_name: ct-backup
            restart: unless-stopped
            user: "1024:100"
            environment:
              HB_URL: {ADRESSE}
              HB_TOKEN_FILE: /run/ct/token
              HB_TIME: "20:00"
              TZ: Europe/Vienna
              HOME: /tmp
            volumes:
              - /volume2/Storage/Sicherungen/Cryptotracker:/backup
              - ./token:/run/ct/token:ro
            logging:
              driver: json-file
              options:
                max-size: "1m"
                max-file: "3"

        """;

    internal static byte[] Packe(Uri adresse, string schluessel)
    {
        var strom = new MemoryStream();
        using (var zip = new ZipArchive(strom, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, inhalt) in new[] { ("docker-compose.yml", Compose.Replace("{ADRESSE}", adresse.GetLeftPart(UriPartial.Authority))), ("token", schluessel) })
            {
                using var ziel = zip.CreateEntry(name).Open();
                // Auf der NAS läuft Linux: Zeilenenden ohne \r.
                ziel.Write(Encoding.UTF8.GetBytes(inhalt.ReplaceLineEndings("\n")));
            }
        return strom.ToArray();
    }
}
