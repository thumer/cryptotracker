using System.Globalization;
using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <summary>Ein Teil eines Verkaufs, einer Zahlung oder eines Tauschs mit seiner steuerlichen Behandlung.</summary>
public sealed record Ergebnisteil(
    string PostenId, Topf Topf, DateOnly Angeschafft, decimal Menge, decimal? Erloes, decimal? Kosten, decimal? Gewinn, Behandlung Behandlung)
{
    internal static Ergebnisteil Aus(Realisierung r)
        => new(r.PostenId, r.Topf, r.Angeschafft, r.Menge, r.Erloes, r.Anschaffungskosten, r.Gewinn, r.Behandlung);
}

/// <param name="Saetze">Der Weg in wenigen Sätzen.</param>
/// <param name="Platz">Nur beim Weg zu einem Bestand.</param>
/// <param name="Vorgang">Nur beim Weg zu einem Vorgang.</param>
/// <param name="Angaben">Je Vorgang im Bild, was es zum Nachsehen gibt; fehlt, wo nichts da ist.</param>
public sealed record Herkunftsantwort(
    string Symbol, decimal Menge, decimal Einstand, IReadOnlyList<string> Saetze, Flussbild Bild, Platz? Platz, string? Person,
    Vorgangszeile? Vorgang, IReadOnlyList<Ergebnisteil> Teile, IReadOnlyDictionary<string, Buchungsangabe> Angaben);

public static class Herkunftsauskunft
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    public static Herkunftsantwort? ZumBestand(Grundlage grundlage, Kursliste kurse, string wallet, string symbol, Topf? topf, DateOnly heute)
    {
        var posten = grundlage.Ergebnis.Bestand.Where(p => p.Wallet == wallet && p.Symbol == symbol && (topf is null || p.Topf == topf)).ToList();
        if (posten.Count == 0)
            return null;

        var namen = new Walletnamen(grundlage.Entscheidungen);
        var bild = Flussbild.Erstelle(Weg.ZumBestand(grundlage.Ergebnis, wallet, symbol, topf), namen, heute);
        // Liegen beide Töpfe da und es ist keiner gewählt, gilt keine der beiden steuerlichen Angaben für alles.
        var platz = posten.Select(p => p.Topf).Distinct().Count() == 1
            ? Bestandsauskunft.Platz(wallet, posten[0].Topf, posten, kurse.Fuer(symbol), namen)
            : null;
        return new Herkunftsantwort(
            symbol, posten.Sum(p => p.Menge), Steuerregeln.AufCent(posten.Sum(p => p.Einstand)), Saetze(bild, symbol), bild, platz, namen.Person(wallet), null, [], Angaben(grundlage, bild));
    }

    /// <param name="heute">Mit Angabe läuft das Bild über den Vorgang hinaus bis zu diesem Tag. Zahlen und Sätze beschreiben immer nur den Weg bis zum Vorgang.</param>
    public static Herkunftsantwort? ZumVorgang(Grundlage grundlage, string id, DateOnly? heute = null)
    {
        if (Vorgangsliste.Finde(grundlage, id) is not { } zeile)
            return null;

        var namen = new Walletnamen(grundlage.Entscheidungen);
        var bild = Flussbild.Erstelle(Weg.ZumVorgang(grundlage.Ergebnis, id), namen, null);
        var ganz = heute is null ? bild : Flussbild.Erstelle(Weg.DurchVorgang(grundlage.Ergebnis, id), namen, heute, vomAnfang: true);
        var teile = grundlage.Ergebnis.Realisierungen.Where(r => r.VorgangId == id).Select(Ergebnisteil.Aus).ToList();
        var symbol = (zeile.NachSymbol ?? zeile.VonSymbol)!;
        return new Herkunftsantwort(
            symbol, (zeile.NachMenge ?? zeile.VonMenge)!.Value, Steuerregeln.AufCent(bild.Faeden.Sum(f => f.Einstand)), Saetze(bild, symbol), ganz,
            null, zeile.Person, zeile, teile, Angaben(grundlage, ganz));
    }

    internal static Dictionary<string, Buchungsangabe> Angaben(Grundlage grundlage, Flussbild bild)
    {
        var ids = bild.Faeden.SelectMany(f => f.Schritte).Select(s => s.VorgangId).OfType<string>().ToHashSet();
        return grundlage.Uebernahme.Vorgaenge.Where(v => ids.Contains(v.Id)).Select(v => (v.Id, Angabe: Blockexplorer.Fuer(v)))
            .Where(x => !string.IsNullOrWhiteSpace(x.Angabe.Notiz) || x.Angabe.Links.Count > 0 || x.Angabe.Empfaenger is not null).ToDictionary(x => x.Id, x => x.Angabe);
    }

    private static List<string> Saetze(Flussbild bild, string symbol)
    {
        if (bild.Faeden.Count == 0)
            return ["Zu diesem Vorgang gibt es keinen Weg, weil die Coins im Bestand gefehlt haben."];

        var saetze = new List<string>();
        var anfaenge = bild.Faeden.Select(f => f.Schritte[0]).DistinctBy(s => s.VorgangId).ToList();
        var kaeufe = anfaenge.Where(s => s.Art == StationArt.Kauf).ToList();
        var kostenlos = anfaenge.Count(s => s.Art == StationArt.Zugang);
        var unbelegt = anfaenge.Count(s => s.Art == StationArt.Unbelegt);

        if (kaeufe.Count > 0)
            saetze.Add(kaeufe.Count == 1
                ? $"Alles begann mit einem Kauf am {Tag(kaeufe[0].Tag)}."
                : $"Alles begann mit {kaeufe.Count} Käufen {Zeitraum(kaeufe)}.");
        if (kostenlos > 0)
            saetze.Add(kostenlos == 1 ? "Ein Zugang war kostenlos." : $"{kostenlos} Zugänge waren kostenlos.");
        if (unbelegt > 0)
            saetze.Add(unbelegt == 1 ? "Bei einem Anfang fehlt der Beleg." : $"Bei {unbelegt} Anfängen fehlt der Beleg.");

        var getauscht = bild.Faeden.SelectMany(f => f.Schritte).Any(s => s.Art == StationArt.Tausch);
        var umwege = bild.Faeden.SelectMany(f => f.Schritte).Select(s => s.Symbol).Where(s => s != symbol).Distinct().ToList();
        if (umwege.Count > 0)
            saetze.Add(bild.Faeden.All(f => f.Schritte.Any(s => s.Symbol != symbol))
                ? $"Das Geld steckte vorher in {Aufzaehlung(umwege)}."
                : $"Ein Teil des Geldes steckte vorher in {Aufzaehlung(umwege)}.");
        else if (!getauscht)
            saetze.Add("Die Coins wurden nie getauscht.");
        return saetze;
    }

    private static string Zeitraum(List<Fadenschritt> schritte)
    {
        var (von, bis) = (schritte.Min(s => s.Tag), schritte.Max(s => s.Tag));
        return von == bis ? $"am {Tag(von)}" : $"zwischen {Tag(von)} und {Tag(bis)}";
    }

    private static string Tag(DateOnly tag) => tag.ToString("dd.MM.yyyy", Deutsch);

    private static string Aufzaehlung(List<string> teile) => teile.Count == 1 ? teile[0] : $"{string.Join(", ", teile[..^1])} und {teile[^1]}";
}
