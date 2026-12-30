using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application;

/// <summary>Alles, was der Fachkern aus den übernommenen Daten gerechnet hat.</summary>
/// <param name="FehlendeKurse">Tageskurse, die der Übernahme gefehlt haben.</param>
/// <param name="Beispiel">Erfundene Daten statt der eigenen.</param>
public sealed record Grundlage(
    Entscheidungen Entscheidungen, Uebernahmeergebnis Uebernahme, Ergebnis Ergebnis,
    IReadOnlyList<(string Symbol, DateOnly Tag)> FehlendeKurse, bool Beispiel)
{
    public Zuordnungsbuch Buch { get; init; } = Zuordnungsbuch.Leer;

    /// <summary>Tageskurse in Euro, aus denen die Übernahme einen Marktwert gerechnet hat.</summary>
    public IReadOnlyDictionary<(string Symbol, DateOnly Tag), decimal> GenutzteKurse { get; init; } = new Dictionary<(string, DateOnly), decimal>();

    public static Grundlage Berechne(
        Entscheidungen entscheidungen, IEnumerable<Handelszeile> handel, IEnumerable<Transaktionszeile> transaktionen,
        IReadOnlyDictionary<string, decimal?> kurse, Zuordnungsbuch? buch = null, bool beispiel = false)
    {
        var fehlend = new HashSet<(string, DateOnly)>();
        var genutzt = new Dictionary<(string, DateOnly), decimal>();
        var uebernahme = new Uebernehmer(entscheidungen, (symbol, tag) =>
        {
            if (kurse.TryGetValue(Kursschluessel(symbol, tag), out var kurs))
            {
                if (kurs is { } k)
                    genutzt[(symbol, tag)] = k;
                return kurs;
            }
            fehlend.Add((symbol, tag));
            return null;
        }).Uebernimm(handel, transaktionen);
        var ergebnis = Bestandsrechner.Berechne(entscheidungen.Wallets, uebernahme.Vorgaenge, (buch ?? Zuordnungsbuch.Leer).Zuordnungen());
        return new Grundlage(entscheidungen, uebernahme, ergebnis, fehlend.ToList(), beispiel) { Buch = buch ?? Zuordnungsbuch.Leer, GenutzteKurse = genutzt };
    }

    /// <summary>Dasselbe mit einer anderen Zuordnung für einen Vorgang; gespeichert wird nichts.</summary>
    /// <param name="teile"><c>null</c> für die Standardregel.</param>
    public Grundlage MitZuordnung(string vorgangId, IReadOnlyList<Zuordnung>? teile)
    {
        var zuordnungen = Buch.Zuordnungen();
        if (teile is null)
            zuordnungen.Remove(vorgangId);
        else
            zuordnungen[vorgangId] = teile;
        return this with { Ergebnis = Bestandsrechner.Berechne(Entscheidungen.Wallets, Uebernahme.Vorgaenge, zuordnungen) };
    }

    public static string Kursschluessel(string symbol, DateOnly tag) => $"{symbol}|{tag:yyyy-MM-dd}";
}

public interface IGrundlagenquelle
{
    Grundlage Lade();

    /// <summary>Schreibt eine Entscheidung der Person dauerhaft fest; die nächste <see cref="Lade"/> rechnet damit.</summary>
    void Aendere(Func<Zuordnungsbuch, Zuordnungsbuch> aenderung);
}

/// <summary>Schreibt einen Nachweis als Datei.</summary>
/// <param name="stand">Steht in der Datei: „Festgeschrieben am …“ oder „Entwurf vom …“.</param>
public interface INachweisschreiber
{
    byte[] Excel(Nachweis nachweis, Nachweisstand stand);
    byte[] Pdf(Nachweis nachweis, Nachweisstand stand);
}

/// <param name="Fassung"><c>null</c> bei einem Entwurf.</param>
public sealed record Nachweisstand(DateTimeOffset Zeit, int? Fassung);

/// <summary>Bewahrt die Nachweise festgeschriebener Jahre unverändert auf.</summary>
public interface INachweisablage
{
    void Lege(string name, byte[] inhalt);
    /// <returns><c>null</c>, wenn es die Datei nicht gibt.</returns>
    byte[]? Hole(string name);
}

/// <param name="Stand"><c>null</c>, wenn keine Kurse abrufbar sind.</param>
public sealed record Kursliste(DateTimeOffset? Stand, IReadOnlyDictionary<string, decimal> Euro)
{
    public static readonly Kursliste Leer = new(null, new Dictionary<string, decimal>());

    public decimal? Fuer(string symbol) => Euro.TryGetValue(symbol, out var kurs) ? kurs : null;
}

/// <summary>Aktuelle Kurse in Euro. Wer sie liefert, erfährt nicht, welche Coins gebraucht werden.</summary>
public interface IKursquelle
{
    Task<Kursliste> LadeAsync(CancellationToken abbruch);
}
