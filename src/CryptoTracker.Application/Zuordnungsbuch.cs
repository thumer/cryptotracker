using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <summary>Eine Entscheidung der Person, welche Coins bei einem Vorgang gegangen sind.</summary>
/// <param name="Teile"><c>null</c> heißt: ab hier gilt wieder die Standardregel.</param>
/// <param name="AltbestandFreigegeben">Die Person hat ausdrücklich bestätigt, dass Altbestand gehen darf.</param>
public sealed record Zuordnungseintrag(
    string VorgangId, DateTimeOffset Zeit, IReadOnlyList<Zuordnung>? Teile, bool AltbestandFreigegeben, string? Begruendung);

/// <summary>Ein geplanter Verkauf mit dem Ergebnis, das damals angezeigt wurde. Er bucht nichts.</summary>
public sealed record Vormerkung(
    string Id, DateTimeOffset Zeit, string Wallet, string Symbol, decimal Menge, decimal Kurs, IReadOnlyList<Zuordnung> Teile,
    bool AltbestandFreigegeben, decimal Erloes, decimal? Gewinn, decimal? Steuer, string? Notiz);

/// <summary>
/// Alles, was die Person in der Anwendung festgelegt hat. Entscheidungen werden nur angefügt, nie geändert oder gelöscht:
/// Das Buch ist der Beleg, wann welche Wahl getroffen wurde.
/// </summary>
public sealed record Zuordnungsbuch
{
    public static readonly Zuordnungsbuch Leer = new();

    public IReadOnlyList<Zuordnungseintrag> Eintraege { get; init; } = [];
    public IReadOnlyList<Vormerkung> Vormerkungen { get; init; } = [];
    public IReadOnlyList<Jahreseintrag> Jahre { get; init; } = [];
    public IReadOnlyList<Verjaehrungseintrag> Verjaehrungen { get; init; } = [];

    /// <summary>Die gültige Entscheidung zu einem Vorgang ist die letzte.</summary>
    public Zuordnungseintrag? Gueltig(string vorgangId) => Eintraege.LastOrDefault(e => e.VorgangId == vorgangId) is { Teile: not null } e ? e : null;

    public Dictionary<string, IReadOnlyList<Zuordnung>> Zuordnungen()
    {
        var gueltig = new Dictionary<string, IReadOnlyList<Zuordnung>>();
        foreach (var e in Eintraege)
            if (e.Teile is null)
                gueltig.Remove(e.VorgangId);
            else
                gueltig[e.VorgangId] = e.Teile;
        return gueltig;
    }

    /// <summary>Der gültige Abschluss; <c>null</c>, wenn das Jahr nie festgeschrieben oder wieder geöffnet wurde.</summary>
    public Jahresabschluss? Abschluss(string person, int jahr) => Jahre.LastOrDefault(j => j.Person == person && j.Jahr == jahr)?.Abschluss;

    /// <summary>Alle Jahre, die derzeit festgeschrieben sind.</summary>
    public IEnumerable<(string Person, int Jahr)> Abschluesse()
        => Jahre.Select(j => (j.Person, j.Jahr)).Distinct().Where(j => Abschluss(j.Person, j.Jahr) is not null);

    /// <summary>Seit wann ein Jahr als verjährt vermerkt ist; <c>null</c>, wenn es das nicht ist.</summary>
    public DateTimeOffset? Verjaehrt(string person, int jahr)
        => Verjaehrungen.LastOrDefault(v => v.Person == person && v.Jahr == jahr) is { Verjaehrt: true } v ? v.Zeit : null;

    public Zuordnungsbuch Mit(Verjaehrungseintrag eintrag) => this with { Verjaehrungen = [.. Verjaehrungen, eintrag] };
    public Zuordnungsbuch Mit(Jahreseintrag eintrag) => this with { Jahre = [.. Jahre, eintrag] };
    public Zuordnungsbuch Mit(Zuordnungseintrag eintrag) => this with { Eintraege = [.. Eintraege, eintrag] };
    public Zuordnungsbuch Mit(Vormerkung vormerkung) => this with { Vormerkungen = [.. Vormerkungen, vormerkung] };
    public Zuordnungsbuch OhneVormerkung(string id) => this with { Vormerkungen = Vormerkungen.Where(v => v.Id != id).ToList() };
}
