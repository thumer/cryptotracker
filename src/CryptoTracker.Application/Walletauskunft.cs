using System.Globalization;
using CryptoTracker.Domain;

namespace CryptoTracker.Application;

/// <param name="Coins">Alles, was je in diesem Wallet lag; zuerst, worin die meisten Euro steckten.</param>
/// <param name="Leer">Heute liegt nichts mehr darin.</param>
public sealed record Walletinhalt(string Wallet, string Walletname, string Person, IReadOnlyList<string> Coins, bool Leer);

public sealed record Walletbuchung(string VorgangId, DateOnly Tag, decimal Menge);

/// <summary>Gleichartige Buchungen in ein Wallet oder aus ihm.</summary>
/// <param name="Wallet">Das eigene Wallet auf der anderen Seite; <c>null</c>, wenn dort keines ist.</param>
/// <param name="Symbol">Der andere Coin bei einem Tausch.</param>
/// <param name="Euro">Bezahlt oder erlöst; <c>null</c>, wo keine Euro geflossen sind oder der Kurs fehlt.</param>
/// <param name="Buchungen">Die älteste zuerst.</param>
public sealed record Walletzeile(
    Vorgangsart Art, string? Wallet, string? Walletname, string? Person, string? Symbol, decimal Menge, decimal? Euro, IReadOnlyList<Walletbuchung> Buchungen);

/// <summary>Womit der Weg der Coins begann oder endete, die in einem Wallet lagen. Das muss nicht in diesem Wallet geschehen sein.</summary>
/// <param name="Art"><c>null</c>, wenn die Coins heute noch da sind.</param>
/// <param name="Euro">Bezahlt, erlöst oder bei vorhandenen Coins ursprünglich eingesetzt; <c>null</c>, wo keine Euro geflossen sind oder der Kurs fehlt.</param>
public sealed record Geldzeile(Vorgangsart? Art, string Walletname, string Person, string Symbol, decimal Menge, decimal? Euro, DateOnly Von, DateOnly Bis);

public sealed record Walletantwort(
    string Wallet, string Walletname, string Person, string Symbol, IReadOnlyList<Walletzeile> Hinein, IReadOnlyList<Walletzeile> Heraus, decimal Heute,
    IReadOnlyList<string> Saetze, Flussbild Bild, IReadOnlyList<Geldzeile> Anfaenge, IReadOnlyList<Geldzeile> Enden, IReadOnlyDictionary<string, Buchungsangabe> Angaben);

/// <summary>Ein Wallet als Ganzes: links hinein, rechts heraus, und der volle Weg der Coins dazwischen.</summary>
public static class Walletauskunft
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    private sealed record Teil(Vorgangsart Art, string? Wallet, string? Symbol, string VorgangId, DateTimeOffset Zeit, decimal Menge, decimal? Euro);

    public static IReadOnlyList<Walletinhalt> Alle(Grundlage grundlage)
    {
        var namen = new Walletnamen(grundlage.Entscheidungen);
        var belegt = grundlage.Ergebnis.Bestand.Select(p => p.Wallet).ToHashSet();
        var je = grundlage.Ergebnis.Entstanden.Values.GroupBy(p => p.Wallet).ToDictionary(g => g.Key);
        return grundlage.Entscheidungen.Wallets.Where(w => je.ContainsKey(w.Name))
            .Select(w => new Walletinhalt(
                w.Name, namen.Name(w.Name), w.Person,
                je[w.Name].GroupBy(p => p.Symbol).OrderByDescending(g => g.Sum(p => p.Einstand)).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).ToList(),
                !belegt.Contains(w.Name)))
            .ToList();
    }

    public static Walletantwort? Erstelle(Grundlage grundlage, string wallet, string symbol, DateOnly heute)
    {
        var e = grundlage.Ergebnis;
        var weg = Weg.DurchWallet(e, wallet, symbol);
        if (weg.Bloecke.Count == 0)
            return null;

        var namen = new Walletnamen(grundlage.Entscheidungen);
        var vorgaenge = grundlage.Uebernahme.Vorgaenge.ToDictionary(v => v.Id);
        var erloese = e.Realisierungen.Where(r => r.Art != RealisierungArt.Tausch).ToLookup(r => (r.VorgangId, r.PostenId), r => r.Erloes);
        bool Hier(string? postenId) => postenId is not null && e.Entstanden[postenId] is var p && p.Wallet == wallet && p.Symbol == symbol;
        decimal? Erloes(string vorgangId, string postenId) => erloese[(vorgangId, postenId)].ToList() is { Count: > 0 } w && w.All(x => x is not null) ? w.Sum() : null;

        var hinein = e.Bewegungen.Where(b => Hier(b.NachPostenId)).Select(b =>
        {
            var von = b.VonPostenId is { } id ? e.Entstanden[id] : null;
            return new Teil(Art(b), von?.Wallet == wallet ? null : von?.Wallet, von?.Symbol == symbol ? null : von?.Symbol, b.VorgangId, b.Zeit, b.NachMenge,
                b.Art == BewegungArt.Kauf ? e.Entstanden[b.NachPostenId!].Einstand : null);
        }).ToList();
        var heraus = e.Bewegungen.Where(b => Hier(b.VonPostenId)).Select(b =>
        {
            var nach = b.NachPostenId is { } id ? e.Entstanden[id] : null;
            // Nach einem Schwund rechnet die Bewegung in ursprünglichen Einheiten; hier zählt, was wirklich hinausging.
            var menge = e.Entnahmen[b.VorgangId].Genommen.FirstOrDefault(p => p.Id == b.VonPostenId)?.Menge ?? b.VonMenge;
            return new Teil(Art(b), nach?.Wallet == wallet ? null : nach?.Wallet, nach?.Symbol == symbol ? null : nach?.Symbol, b.VorgangId, b.Zeit, menge,
                nach is null ? Erloes(b.VorgangId, b.VonPostenId!) : null);
        }).Concat(vorgaenge.Values.OfType<Abgang>().Where(a => a.Art == AbgangArt.Schwund && a.Wallet == wallet && a.Symbol == symbol
                && !e.Hinweise.Any(h => h.VorgangId == a.Id && h.Code == HinweisCode.BestandReichtNicht))
            .Select(a => new Teil(Vorgangsart.Fehltausch, null, null, a.Id, a.Zeit, a.Menge, null))).ToList();

        var da = e.Bestand.Where(p => p.Wallet == wallet && p.Symbol == symbol).Sum(p => p.Menge);
        var bild = Flussbild.Erstelle(weg, namen, heute, vomAnfang: true);
        return new Walletantwort(
            wallet, namen.Name(wallet), namen.Person(wallet), symbol, Zeilen(hinein), Zeilen(heraus), da,
            Saetze(symbol, hinein, heraus, da, e.Entstanden.Values.Where(p => p.Wallet == wallet && p.Symbol == symbol && WarSchonHier(p)).Sum(p => p.Menge)), bild,
            Geld(weg.Ursprung.Select(b => (Art: (Vorgangsart?)Ursprungsart(b), b.PostenId, b.Menge, Euro: b.Art == BewegungArt.Kauf ? b.Einstand : (decimal?)null, Tag: Steuerregeln.Tag(b.Zeit)))),
            Geld(weg.Faeden.Select(f => f.Ende is { } ende
                ? (Art: (Vorgangsart?)Endart(ende), ende.PostenId, ende.Menge, Euro: Erloes(ende.VorgangId, ende.PostenId), Tag: Steuerregeln.Tag(ende.Zeit))
                : (Art: null, f.Schritte[^1].PostenId, f.Schritte[^1].Menge, Euro: f.Einstand, Tag: heute))),
            Herkunftsauskunft.Angaben(grundlage, bild));

        // Fehlte etwas im Bestand, steht derselbe Vorgang für zweierlei; auch die Gebühr einer Überweisung kann ganze Posten verbrauchen.
        Vorgangsart Art(Bewegung b) => b.Art switch
        {
            BewegungArt.Unbelegt => Vorgangsart.Unbelegt,
            BewegungArt.Abgang when vorgaenge[b.VorgangId] is Transfer => Vorgangsart.Gebuehr,
            _ => Vorgangsliste.Art(vorgaenge[b.VorgangId], namen)
        };
        Vorgangsart Ursprungsart(WegBlock b) => b.Art == BewegungArt.Unbelegt ? Vorgangsart.Unbelegt : Vorgangsliste.Art(vorgaenge[b.VorgangId], namen);
        Vorgangsart Endart(WegEnde ende) => ende.Art == BewegungArt.Abgang && vorgaenge[ende.VorgangId] is Transfer ? Vorgangsart.Gebuehr : Vorgangsliste.Art(vorgaenge[ende.VorgangId], namen);

        bool WarSchonHier(Posten posten)
        {
            for (var id = posten.VorgaengerId; id is not null; id = e.Entstanden[id].VorgaengerId)
                if (Hier(id))
                    return true;
            return false;
        }

        List<Walletzeile> Zeilen(List<Teil> teile) => teile.GroupBy(t => (t.Art, t.Wallet, t.Symbol))
            .Select(g => new Walletzeile(
                g.Key.Art, g.Key.Wallet, g.Key.Wallet is { } w ? namen.Name(w) : null, g.Key.Wallet is { } x ? namen.Person(x) : null, g.Key.Symbol,
                g.Sum(t => t.Menge), Summe(g.Select(t => t.Euro)),
                g.GroupBy(t => t.VorgangId).Select(v => new Walletbuchung(v.Key, Steuerregeln.Tag(v.First().Zeit), v.Sum(t => t.Menge))).OrderBy(b => b.Tag).ToList()))
            .OrderByDescending(z => z.Menge).ToList();

        List<Geldzeile> Geld(IEnumerable<(Vorgangsart? Art, string PostenId, decimal Menge, decimal? Euro, DateOnly Tag)> teile) => teile
            .GroupBy(t => (t.Art, e.Entstanden[t.PostenId].Wallet, e.Entstanden[t.PostenId].Symbol))
            .Select(g => new Geldzeile(
                g.Key.Art, namen.Name(g.Key.Wallet), namen.Person(g.Key.Wallet), g.Key.Symbol, g.Sum(t => t.Menge), Summe(g.Select(t => t.Euro)), g.Min(t => t.Tag), g.Max(t => t.Tag)))
            .OrderByDescending(z => z.Euro ?? 0m).ThenByDescending(z => z.Menge).ToList();
    }

    /// <summary>Fehlt ein Betrag, wäre jede Summe falsch.</summary>
    private static decimal? Summe(IEnumerable<decimal?> betraege)
        => betraege.ToList() is var alle && alle.All(b => b is not null) ? Steuerregeln.AufCent(alle.Sum()!.Value) : null;

    private static List<string> Saetze(string symbol, List<Teil> hinein, List<Teil> heraus, decimal da, decimal mehrfach)
    {
        string Menge(decimal menge) => $"{Math.Round(menge, 8).ToString("#,0.########", Deutsch)} {symbol}";

        var saetze = new List<string>
        {
            $"Hinein kamen {Menge(hinein.Sum(t => t.Menge))}, heraus gingen {Menge(heraus.Sum(t => t.Menge))}. {(da > 0m ? $"Heute sind noch {Menge(da)} da." : "Heute ist nichts mehr da.")}"
        };
        if (mehrfach > 0m)
            saetze.Add($"{Menge(mehrfach)} kamen nach einem Umweg ein zweites Mal und zählen deshalb öfter.");

        static bool Eigen(Teil t) => t.Art is Vorgangsart.Transfer or Vorgangsart.Uebergabe;
        // Nur wenn hier nie gekauft, verkauft oder getauscht wurde, ist der Unterschied das, was dabei verloren ging oder dazukam.
        var nurGelagert = !hinein.Concat(heraus).Any(t => t.Symbol is not null || t.Art is Vorgangsart.Kauf or Vorgangsart.Verkauf or Vorgangsart.Zahlung);
        var (kam, ging) = (hinein.Where(Eigen).Sum(t => t.Menge), heraus.Where(Eigen).Sum(t => t.Menge));
        if (nurGelagert && da == 0m && kam > 0m && ging > 0m && Math.Round(kam - ging, 8) != 0m)
            saetze.Add($"Von anderen eigenen Wallets kamen {Menge(kam)}, dorthin gingen {Menge(ging)}: {Menge(Math.Abs(kam - ging))} {(kam > ging ? "weniger" : "mehr")}.");
        return saetze;
    }
}
