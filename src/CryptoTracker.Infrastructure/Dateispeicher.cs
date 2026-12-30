using CryptoTracker.Application;

namespace CryptoTracker.Infrastructure;

/// <param name="Nummer">Ändert sich mit jedem Schreiben.</param>
public sealed record Dateistand(string Name, long Nummer, DateTimeOffset Zeit);

/// <summary>Wo die Dateien der <see cref="Datenablage"/> liegen: in der Datenbank oder in einem Ordner. Namen sind mit „/“ getrennt.</summary>
public interface IDateispeicher
{
    IReadOnlyList<Dateistand> Stand();

    /// <returns><c>null</c>, wenn es die Datei nicht gibt.</returns>
    byte[]? Lies(string name);

    /// <summary>Schreibt alle oder keine.</summary>
    void Schreibe(IReadOnlyList<Abzugsdatei> dateien);

    /// <summary>Einstellungen dieser Anwendung. Sie gehören nicht zu den Daten und stehen in keiner Sicherung.</summary>
    byte[]? LiesEinstellung(string name);

    /// <param name="inhalt"><c>null</c> löscht sie endgültig.</param>
    void SchreibeEinstellung(string name, byte[]? inhalt);
}

/// <summary>Ein Ordner auf diesem Rechner; die Einstellungen liegen als Dateien daneben.</summary>
internal sealed class Ordnerspeicher(string ordner) : IDateispeicher
{
    private const string Unfertig = ".neu";

    public IReadOnlyList<Dateistand> Stand() => !Directory.Exists(ordner) ? [] : Directory.EnumerateFiles(ordner, "*", SearchOption.AllDirectories)
        .Where(p => !p.EndsWith(Unfertig, StringComparison.Ordinal))
        .Select(p => (Name: Path.GetRelativePath(ordner, p).Replace('\\', '/'), Zeit: File.GetLastWriteTimeUtc(p)))
        .Where(d => !Datenablage.Einstellungen.Contains(d.Name))
        .OrderBy(d => d.Name, StringComparer.Ordinal).Select(d => new Dateistand(d.Name, d.Zeit.Ticks, d.Zeit)).ToList();

    public byte[]? Lies(string name) => File.Exists(Pfad(name)) ? File.ReadAllBytes(Pfad(name)) : null;

    public void Schreibe(IReadOnlyList<Abzugsdatei> dateien)
    {
        foreach (var d in dateien)
        {
            var pfad = Pfad(d.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(pfad)!);
            // Erst vollständig daneben schreiben, dann austauschen: Ein Absturz mittendrin darf keine Entscheidung kosten.
            File.WriteAllBytes(pfad + Unfertig, d.Inhalt);
            File.Move(pfad + Unfertig, pfad, overwrite: true);
        }
    }

    public byte[]? LiesEinstellung(string name) => Lies(name);

    public void SchreibeEinstellung(string name, byte[]? inhalt)
    {
        if (inhalt is null)
            File.Delete(Pfad(name));
        else
            Schreibe([new Abzugsdatei(name, inhalt)]);
    }

    public string Pfad(string name) => Path.Combine(ordner, name);
}
