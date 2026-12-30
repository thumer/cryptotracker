using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using CryptoTracker.Application;

namespace CryptoTracker.Infrastructure;

public sealed record Paketdatei(string Name, long Bytes, string Sha256);

/// <summary>Was für eine Person und ein Jahr herauskam; daran zeigt sich nach dem Zurückspielen, ob wieder dasselbe herauskommt.</summary>
public sealed record Paketjahr(string Person, int Jahr, string Pruefsumme);

public sealed record Paketliste(int Format, DateTimeOffset Zeit, string Version, IReadOnlyList<Paketdatei> Dateien, IReadOnlyList<Paketjahr> Jahre);

/// <summary>
/// Ein Abzug als eine einzige ZIP-Datei. Auch die Nachweise stecken darin, obwohl sie sich nie ändern: Einzeln stünden
/// ihre Namen, also Personen und Jahre, unverschlüsselt auf der NAS.
/// </summary>
public static class Sicherungspaket
{
    private const int Format = 1;
    private const string Liste = "inhalt.json", Ordner = "daten/";

    public static byte[] Packe(Datenabzug abzug, DateTimeOffset zeit, string version)
    {
        var strom = new MemoryStream();
        using (var zip = new ZipArchive(strom, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Lege(string name, byte[] inhalt)
            {
                using var ziel = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                ziel.Write(inhalt);
            }

            var liste = new Paketliste(Format, zeit, version, abzug.Dateien.Select(d => new Paketdatei(d.Name, d.Inhalt.Length, Sha256(d.Inhalt))).ToList(), Jahre(abzug.Grundlage));
            Lege(Liste, JsonSerializer.SerializeToUtf8Bytes(liste));
            foreach (var datei in abzug.Dateien)
                Lege(Ordner + datei.Name, datei.Inhalt);
        }
        return strom.ToArray();
    }

    /// <summary>Gibt nur heraus, was vollständig und unverändert ist.</summary>
    public static (Paketliste Liste, IReadOnlyList<Abzugsdatei> Dateien) Entpacke(byte[] paket)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(paket), ZipArchiveMode.Read);
            byte[] Lies(string name)
            {
                using var quelle = (zip.GetEntry(name) ?? throw new Sicherungsfehler("In der Sicherung fehlt eine Datei.")).Open();
                var ziel = new MemoryStream();
                quelle.CopyTo(ziel);
                return ziel.ToArray();
            }

            var liste = JsonSerializer.Deserialize<Paketliste>(Lies(Liste)) ?? throw new Sicherungsfehler("Das Verzeichnis der Sicherung ist leer.");
            if (liste.Format != Format)
                throw new Sicherungsfehler($"Diese Sicherung hat das Format {liste.Format}. Dafür braucht es die Version {liste.Version} des Cryptotrackers.");
            var dateien = liste.Dateien.Select(d => new Abzugsdatei(d.Name, Lies(Ordner + d.Name))).ToList();
            foreach (var (soll, ist) in liste.Dateien.Zip(dateien))
                if (Sha256(ist.Inhalt) != soll.Sha256)
                    throw new Sicherungsfehler("Eine Datei in der Sicherung ist nicht mehr dieselbe.");
            return (liste, dateien);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException)
        {
            throw new Sicherungsfehler("Der Inhalt der Sicherung lässt sich nicht lesen.", e);
        }
    }

    public static IReadOnlyList<Paketjahr> Jahre(Grundlage grundlage)
    {
        return grundlage.Uebernahme.Vorgaenge
            .SelectMany(v => Jahressperre.Personen(grundlage, v).Select(p => (Person: p, Domain.Steuerregeln.Tag(v.Zeit).Year)))
            .Distinct().OrderBy(x => x.Person, StringComparer.Ordinal).ThenBy(x => x.Year)
            .Select(x => new Paketjahr(x.Person, x.Year, Jahressperre.Pruefsumme(grundlage, x.Person, x.Year))).ToList();
    }

    public static string Sha256(byte[] inhalt) => Convert.ToHexStringLower(SHA256.HashData(inhalt));
}
