using System.Collections.Concurrent;
using System.Security.Cryptography;
using CryptoTracker.Application;
using Microsoft.EntityFrameworkCore;

namespace CryptoTracker.Infrastructure.Persistence;

/// <summary>Eine Fassung einer Datei. Geschrieben wird immer eine neue; ändern oder löschen lässt die Datenbank nicht zu.</summary>
public sealed class Dateifassung
{
    public const int NameLaenge = 260;

    public long Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Fortlaufend je Name; die höchste gilt.</summary>
    public required int Nummer { get; init; }
    public required byte[] Inhalt { get; init; }
    public required string Sha256 { get; init; }
    public required DateTimeOffset Zeit { get; init; }
    public Guid? BenutzerId { get; init; }
    public required string Benutzer { get; init; }
}

/// <summary>Eine Einstellung dieser Anwendung; sie wird überschrieben und lässt sich löschen.</summary>
public sealed class Einstellungszeile
{
    public required string Name { get; init; }
    public required byte[] Inhalt { get; set; }
    public required DateTimeOffset Zeit { get; set; }
}

/// <summary>Seit dem Lesen hat jemand anderer geschrieben; gespeichert wurde nichts.</summary>
public sealed class Gleichzeitigfehler(string name) : Exception($"Someone else has written '{name}' in the meantime.");

/// <summary>
/// Die Dateien in der Datenbank. Jedes Schreiben legt eine neue Fassung an, mit Zeit und Person; dadurch bleibt nachvollziehbar,
/// wer wann was festgelegt hat.
/// </summary>
internal sealed class Datenbankspeicher(IDbContextFactory<AppDbContext> datenbank, IBearbeiterquelle person, TimeProvider uhr) : IDateispeicher
{
    /// <summary>Zuletzt gelesene Fassungen: Sie ersparen das Übertragen und zeigen beim Schreiben, ob jemand dazwischengekommen ist.</summary>
    private readonly ConcurrentDictionary<string, (int Nummer, byte[] Inhalt)> _gelesen = new();

    public IReadOnlyList<Dateistand> Stand()
    {
        using var db = datenbank.CreateDbContext();
        return db.Dateien.GroupBy(d => d.Name).Select(g => new { Name = g.Key, Nummer = g.Max(d => d.Nummer), Zeit = g.Max(d => d.Zeit) }).ToList()
            .OrderBy(d => d.Name, StringComparer.Ordinal).Select(d => new Dateistand(d.Name, d.Nummer, d.Zeit)).ToList();
    }

    public byte[]? Lies(string name)
    {
        using var db = datenbank.CreateDbContext();
        var nummer = Gueltig(db, name);
        if (nummer == 0)
            return null;
        if (_gelesen.TryGetValue(name, out var bekannt) && bekannt.Nummer == nummer)
            return bekannt.Inhalt;
        var inhalt = db.Dateien.Where(d => d.Name == name && d.Nummer == nummer).Select(d => d.Inhalt).Single();
        _gelesen[name] = (nummer, inhalt);
        return inhalt;
    }

    public void Schreibe(IReadOnlyList<Abzugsdatei> dateien)
    {
        using var db = datenbank.CreateDbContext();
        var (zeit, wer) = (uhr.GetUtcNow(), person.Aktuell);
        var neu = new List<Dateifassung>();
        foreach (var d in dateien)
        {
            var letzte = db.Dateien.Where(x => x.Name == d.Name).OrderByDescending(x => x.Nummer).Select(x => new { x.Nummer, x.Sha256 }).FirstOrDefault();
            var sha = Convert.ToHexStringLower(SHA256.HashData(d.Inhalt));
            if (letzte?.Sha256 == sha)
                continue;
            if (_gelesen.TryGetValue(d.Name, out var bekannt) && bekannt.Nummer != letzte?.Nummer)
                throw new Gleichzeitigfehler(d.Name);
            neu.Add(new Dateifassung { Name = d.Name, Nummer = (letzte?.Nummer ?? 0) + 1, Inhalt = d.Inhalt, Sha256 = sha, Zeit = zeit, BenutzerId = wer.Id, Benutzer = wer.Name });
        }
        db.Dateien.AddRange(neu);
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException e) when (e.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            throw new Gleichzeitigfehler(string.Join(", ", neu.Select(n => n.Name)));
        }
        foreach (var n in neu)
            _gelesen[n.Name] = (n.Nummer, n.Inhalt);
    }

    public byte[]? LiesEinstellung(string name)
    {
        using var db = datenbank.CreateDbContext();
        return db.Einstellungen.Where(e => e.Name == name).Select(e => e.Inhalt).FirstOrDefault();
    }

    public void SchreibeEinstellung(string name, byte[]? inhalt)
    {
        using var db = datenbank.CreateDbContext();
        var zeile = db.Einstellungen.Find(name);
        if (inhalt is null)
        {
            if (zeile is not null)
                db.Einstellungen.Remove(zeile);
        }
        else if (zeile is null)
            db.Einstellungen.Add(new Einstellungszeile { Name = name, Inhalt = inhalt, Zeit = uhr.GetUtcNow() });
        else
            (zeile.Inhalt, zeile.Zeit) = (inhalt, uhr.GetUtcNow());
        db.SaveChanges();
    }

    private static int Gueltig(AppDbContext db, string name) => db.Dateien.Where(d => d.Name == name).Max(d => (int?)d.Nummer) ?? 0;
}
