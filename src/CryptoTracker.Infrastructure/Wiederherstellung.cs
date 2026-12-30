using System.Globalization;
using System.Text.Json;
using CryptoTracker.Application;

namespace CryptoTracker.Infrastructure;

/// <param name="Fehler">Warum sich diese Sicherung nicht zurückspielen lässt; sonst <c>null</c>.</param>
public sealed record Sicherungssatz(string Name, DateTimeOffset Zeit, string Kennung, long Bytes, string? Fehler);

/// <param name="Abweichend">Jahre, in denen heute etwas anderes herauskommt als beim Sichern.</param>
/// <param name="FehlendeNachweise">Festgeschriebene Nachweise, die fehlen oder verändert sind.</param>
public sealed record Wiederhergestellt(string Satz, Paketliste Liste, IReadOnlyList<Paketjahr> Abweichend, IReadOnlyList<string> FehlendeNachweise)
{
    public bool Gleich => Abweichend.Count == 0 && FehlendeNachweise.Count == 0;
}

/// <summary>Liest den Ordner, den das Abholprogramm auf der NAS führt, und bringt eine Sicherung zurück.</summary>
public static class Wiederherstellung
{
    private const string Zeitformat = "yyyy-MM-dd'T'HH-mm-ss'Z'";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Manifestdatei(string Name, long Bytes, string Sha256);
    private sealed record Manifest(int Format, string AppVersion, string KeyId, Manifestdatei Database, IReadOnlyList<Manifestdatei> Files);

    public static DateTimeOffset? Satzzeit(string? name)
        => DateTimeOffset.TryParseExact(name, Zeitformat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var zeit) ? zeit : null;

    /// <summary>Alle Sicherungen, die neueste zuerst. Geprüft wird jede; den privaten Schlüssel braucht das nicht.</summary>
    public static IReadOnlyList<Sicherungssatz> Saetze(string ordner)
    {
        var saetze = Path.Combine(ordner, "sets");
        if (!Directory.Exists(saetze))
            throw new Sicherungsfehler($"In {ordner} liegen keine Sicherungen. Gemeint ist der Ordner, in dem „sets“ liegt.");
        return Directory.EnumerateDirectories(saetze).Select(p => Path.GetFileName(p)!).Where(n => Satzzeit(n) is not null)
            .OrderByDescending(n => n, StringComparer.Ordinal).Select(n => Pruefe(Path.Combine(saetze, n), n)).ToList();
    }

    private static Sicherungssatz Pruefe(string pfad, string name)
    {
        try
        {
            var (manifest, datei) = Lies(pfad);
            return new Sicherungssatz(name, Satzzeit(name)!.Value, manifest.KeyId, datei.Length, null);
        }
        catch (Exception e) when (e is Sicherungsfehler or IOException)
        {
            return new Sicherungssatz(name, Satzzeit(name)!.Value, "", 0, e.Message);
        }
    }

    private static (Manifest, byte[]) Lies(string pfad)
    {
        Manifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(Path.Combine(pfad, "manifest.json")), Json)!;
        }
        catch (JsonException e)
        {
            throw new Sicherungsfehler("manifest.json lässt sich nicht lesen.", e);
        }
        if (manifest.Files.Count > 0)
            throw new Sicherungsfehler("Das ist keine Sicherung des Cryptotrackers.");
        var datei = File.ReadAllBytes(Path.Combine(pfad, "database.hbk"));
        return Sicherungspaket.Sha256(datei) == manifest.Database.Sha256 ? (manifest, datei) : throw new Sicherungsfehler("Die Datei wurde nach dem Abholen verändert oder beschädigt.");
    }

    /// <param name="satz"><c>null</c> für die neueste.</param>
    /// <param name="ziel">Ein neuer oder leerer Ordner; Bestehendes wird nie überschrieben.</param>
    public static Wiederhergestellt Hole(string ordner, string privaterSchluessel, string ziel, string? satz = null)
    {
        ziel = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ziel));
        if (Directory.Exists(ziel) && Directory.EnumerateFileSystemEntries(ziel).Any())
            throw new Sicherungsfehler($"Der Ordner {ziel} ist nicht leer. Zurückgespielt wird nur in einen neuen Ordner.");
        var name = satz ?? Saetze(ordner).FirstOrDefault()?.Name ?? throw new Sicherungsfehler("Es gibt noch keine Sicherung.");
        var pfad = Path.Combine(ordner, "sets", name);
        if (Satzzeit(name) is null || !Directory.Exists(pfad))
            throw new Sicherungsfehler($"Die Sicherung {name} gibt es nicht.");

        using var schluessel = Verschluesselung.LiesPrivat(privaterSchluessel);
        // Geschrieben wird erst, wenn alles entschlüsselt und geprüft ist.
        var (liste, dateien) = Sicherungspaket.Entpacke(Verschluesselung.Entschluessle(Lies(pfad).Item2, schluessel));
        var wege = dateien.Select(d => (Hin: Path.GetFullPath(Path.Combine(ziel, d.Name)), d.Inhalt)).ToList();
        if (wege.Any(w => !w.Hin.StartsWith(ziel + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new Sicherungsfehler("Die Sicherung enthält einen ungültigen Dateinamen.");
        foreach (var (hin, inhalt) in wege)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(hin)!);
            File.WriteAllBytes(hin, inhalt);
        }

        var neu = new LokalerOrdner(ziel);
        var grundlage = neu.Lade();
        var jetzt = Sicherungspaket.Jahre(grundlage).ToHashSet();
        var fehlend = grundlage.Buch.Jahre.Select(j => j.Abschluss).OfType<Jahresabschluss>().SelectMany(a => new[] { a.Excel, a.Pdf })
            .Where(d => neu.Hole(d.Name) is not { } da || Sicherungspaket.Sha256(da) != d.Sha256).Select(d => d.Name).ToList();
        return new Wiederhergestellt(name, liste, liste.Jahre.Where(j => !jetzt.Contains(j)).ToList(), fehlend);
    }
}
