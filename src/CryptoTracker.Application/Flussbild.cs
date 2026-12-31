using CryptoTracker.Domain;

namespace CryptoTracker.Application;

public enum StationArt { Kauf, Zugang, Unbelegt, Tausch, Transfer, Uebergabe, Heute, Verkauf, Zahlung, Abgang }

/// <summary>Ein Kasten im Flussbild. Er fasst einen oder mehrere gleichartige Vorgänge zusammen.</summary>
/// <param name="Spalte">0 ist ganz links, beim Euro.</param>
/// <param name="Bis">Gleich <paramref name="Von"/>, wenn nichts zusammengefasst ist.</param>
/// <param name="Topf"><c>null</c>, wenn beide Töpfe durch diese Station laufen.</param>
public sealed record Station(
    string Id, int Spalte, StationArt Art, DateOnly Von, DateOnly Bis, string Wallet, string Walletname, string Person, string Symbol,
    decimal Menge, decimal Einstand, Topf? Topf, IReadOnlyList<string> Vorgaenge);

public sealed record Fadenschritt(
    string StationId, StationArt Art, DateOnly Tag, string? VorgangId, string Walletname, string Person, string Symbol, decimal Menge);

/// <summary>Dieselben Coins vom ersten Zugang bis zum Ziel. Der Einstand ist die Breite des Fadens.</summary>
/// <param name="Angeschafft">Steuerlicher Anschaffungstag am Ende des Fadens.</param>
public sealed record Faden(decimal Einstand, Topf Topf, DateOnly Angeschafft, IReadOnlyList<Fadenschritt> Schritte);

public sealed record Flussbild(IReadOnlyList<Station> Stationen, IReadOnlyList<Faden> Faeden)
{
    /// <summary>Mehr Kästen übereinander sind nicht mehr lesbar.</summary>
    private const int HoechstensJeSpalte = 6;

    private sealed record Knoten(WegBlock Block, StationArt Art, string Walletname, string Person)
    {
        public DateOnly Tag { get; } = Steuerregeln.Tag(Block.Zeit);
    }

    /// <param name="heute">Letzter Tag für alles, was noch da ist; <c>null</c>, wenn der Weg mit einem Vorgang endet.</param>
    /// <param name="vomAnfang">Zählt die Spalten ab dem Kauf statt ab dem Ziel. So bleibt ein Vorgang ein einziger Kasten, auch wenn seine Coins verschieden weit gingen.</param>
    public static Flussbild Erstelle(Weg weg, Walletnamen namen, DateOnly? heute, bool vomAnfang = false)
    {
        if (weg.Bloecke.Count == 0)
            return new Flussbild([], []);

        var bloecke = weg.Bloecke.ToDictionary(b => b.PostenId);
        var knoten = weg.Bloecke.ToDictionary(b => b.PostenId, b => new Knoten(b, Art(b, bloecke, namen), namen.Name(b.Wallet), namen.Person(b.Wallet)));

        // Vom Ziel aus gezählt: Alles endet rechts in derselben Spalte, und jeder Vorgänger steht weiter links.
        var abstand = new Dictionary<string, int>();
        var tiefe = new Dictionary<string, int>();
        foreach (var faden in weg.Faeden)
            for (var i = 0; i < faden.Schritte.Count; i++)
            {
                var id = faden.Schritte[i].PostenId;
                tiefe[id] = i;
                abstand[id] = Math.Max(abstand.GetValueOrDefault(id), faden.Schritte.Count - 1 - i);
            }
        var letzte = abstand.Values.Max();

        var stationVon = new Dictionary<string, string>();
        var stationen = new List<Station>();
        foreach (var spalte in knoten.Values.GroupBy(k => vomAnfang ? tiefe[k.Block.PostenId] : letzte - abstand[k.Block.PostenId]).OrderBy(g => g.Key))
        {
            var nummer = 0;
            foreach (var gruppe in Gruppiere(spalte.ToList()).OrderBy(g => g.Min(k => k.Block.Zeit)).ThenBy(g => g[0].Block.PostenId, StringComparer.Ordinal))
            {
                var id = $"{spalte.Key}-{nummer++}";
                foreach (var k in gruppe)
                    stationVon[k.Block.PostenId] = id;
                var erster = gruppe[0];
                stationen.Add(new Station(
                    id, spalte.Key, erster.Art, gruppe.Min(k => k.Tag), gruppe.Max(k => k.Tag), erster.Block.Wallet, erster.Walletname, erster.Person, erster.Block.Symbol,
                    gruppe.Sum(k => k.Block.Menge), Steuerregeln.AufCent(gruppe.Sum(k => k.Block.Einstand)), Einheitlich(gruppe.Select(k => k.Block.Topf)),
                    gruppe.OrderBy(k => k.Block.Zeit).Select(k => k.Block.VorgangId).Distinct().ToList()));
            }
        }

        var ziele = new Dictionary<string, Station>();
        var zielstufe = Zielstufe(weg, knoten);
        var faeden = weg.Faeden.Select(faden =>
        {
            var schritte = faden.Schritte.Select(s =>
            {
                var k = knoten[s.PostenId];
                return new Fadenschritt(stationVon[s.PostenId], k.Art, k.Tag, k.Block.VorgangId, k.Walletname, k.Person, k.Block.Symbol, s.Menge);
            }).ToList();
            var ziel = knoten[faden.Schritte[^1].PostenId];
            var menge = faden.Schritte[^1].Menge;
            if (Zielschritt(faden, ziel, menge, heute, zielstufe) is { } ende)
            {
                schritte.Add(ende);
                ziele[ende.StationId] = ziele.TryGetValue(ende.StationId, out var z)
                    ? z with
                    {
                        Menge = z.Menge + menge, Einstand = z.Einstand + faden.Einstand, Topf = z.Topf == ziel.Block.Topf ? z.Topf : null,
                        Von = ende.Tag < z.Von ? ende.Tag : z.Von, Bis = ende.Tag > z.Bis ? ende.Tag : z.Bis,
                        Vorgaenge = ende.VorgangId is { } w && !z.Vorgaenge.Contains(w) ? [.. z.Vorgaenge, w] : z.Vorgaenge
                    }
                    : new Station(ende.StationId, letzte + 1, ende.Art, ende.Tag, ende.Tag, ziel.Block.Wallet, ende.Walletname, ende.Person, ende.Symbol, menge,
                        faden.Einstand, ziel.Block.Topf, ende.VorgangId is { } v ? [v] : []);
            }
            return new Faden(Steuerregeln.AufCent(faden.Einstand), ziel.Block.Topf, ziel.Block.Angeschafft, schritte);
        }).ToList();

        stationen.AddRange(ziele.Values.Select(z => z with { Einstand = Steuerregeln.AufCent(z.Einstand) }));
        return new Flussbild(stationen, faeden);
    }

    private static Fadenschritt? Zielschritt(WegFaden faden, Knoten ziel, decimal menge, DateOnly? heute, Func<WegEnde, object> stufe)
    {
        var ort = $"{ziel.Block.Wallet}-{ziel.Block.Symbol}";
        if (faden.Ende is not { } ende)
            return heute is { } tag ? new Fadenschritt($"ziel-heute-{ort}", StationArt.Heute, tag, null, ziel.Walletname, ziel.Person, ziel.Block.Symbol, menge) : null;
        return new Fadenschritt($"ziel-{Art(ende)}-{ort}-{stufe(ende)}", Art(ende), Steuerregeln.Tag(ende.Zeit), ende.VorgangId, ziel.Walletname, ziel.Person, ziel.Block.Symbol, menge);
    }

    private static StationArt Art(WegEnde ende) => ende.Art switch
    {
        BewegungArt.Verkauf => StationArt.Verkauf,
        BewegungArt.Zahlung => StationArt.Zahlung,
        _ => StationArt.Abgang
    };

    /// <summary>Viele Enden werden wie die anderen Kästen nur so weit zusammengefasst wie nötig.</summary>
    private static Func<WegEnde, object> Zielstufe(Weg weg, Dictionary<string, Knoten> knoten)
    {
        Func<WegEnde, object>[] stufen =
        [
            e => e.VorgangId,
            e => Steuerregeln.Tag(e.Zeit).DayNumber,
            e => $"{Steuerregeln.Tag(e.Zeit):yyyy-MM}",
            e => Steuerregeln.Tag(e.Zeit).Year
        ];
        foreach (var stufe in stufen)
            if (weg.Enden.Select(e => (Art(e), knoten[e.PostenId].Block.Wallet, knoten[e.PostenId].Block.Symbol, stufe(e))).Distinct().Count() <= HoechstensJeSpalte)
                return stufe;
        return _ => "alle";
    }

    private static StationArt Art(WegBlock block, Dictionary<string, WegBlock> bloecke, Walletnamen namen) => block.Art switch
    {
        BewegungArt.Kauf => StationArt.Kauf,
        BewegungArt.Zugang => StationArt.Zugang,
        BewegungArt.Unbelegt => StationArt.Unbelegt,
        BewegungArt.Tausch => StationArt.Tausch,
        BewegungArt.Transfer => block.VorgaengerId is { } v && namen.Person(bloecke[v].Wallet) != namen.Person(block.Wallet)
            ? StationArt.Uebergabe
            : StationArt.Transfer,
        _ => StationArt.Abgang
    };

    /// <summary>Fasst nur so weit zusammen, wie es für die Lesbarkeit nötig ist: je Vorgang, dann je Tag, je Monat, zuletzt alles Gleichartige.</summary>
    private static List<List<Knoten>> Gruppiere(List<Knoten> spalte)
    {
        Func<Knoten, object>[] stufen =
        [
            k => k.Block.VorgangId,
            k => k.Tag,
            k => (k.Tag.Year, k.Tag.Month),
            _ => 0
        ];
        List<List<Knoten>> gruppen = [];
        foreach (var stufe in stufen)
        {
            gruppen = spalte.GroupBy(k => (k.Art, k.Block.Wallet, k.Block.Symbol, stufe(k))).Select(g => g.ToList()).ToList();
            if (gruppen.Count <= HoechstensJeSpalte)
                break;
        }
        return gruppen;
    }

    private static Topf? Einheitlich(IEnumerable<Topf> toepfe)
    {
        var verschieden = toepfe.Distinct().ToList();
        return verschieden.Count == 1 ? verschieden[0] : null;
    }
}
