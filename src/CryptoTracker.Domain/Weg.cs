namespace CryptoTracker.Domain;

/// <summary>Ein Block im Flussbild: der Anteil eines Postens, der zum betrachteten Bestand oder Verkauf gehört.</summary>
/// <param name="Art">Wodurch der Posten entstanden ist.</param>
/// <param name="Einstand">Ursprünglich eingesetzte Euro, die auf diesen Anteil entfallen.</param>
public sealed record WegBlock(
    string PostenId, string VorgangId, DateTimeOffset Zeit, BewegungArt Art, string Wallet, string Symbol, decimal Menge,
    decimal Einstand, Topf Topf, DateOnly Angeschafft, string? VorgaengerId);

/// <summary>Was in den Block <paramref name="NachPostenId"/> hineinfließt.</summary>
public sealed record WegFluss(string VonPostenId, string NachPostenId, string VorgangId, BewegungArt Art, decimal VonMenge, decimal NachMenge);

/// <summary>Womit der Weg endet; bei einem Bestand gibt es kein Ende.</summary>
public sealed record WegEnde(string PostenId, string VorgangId, DateTimeOffset Zeit, BewegungArt Art, decimal Menge);

/// <summary>Eine Station eines Fadens mit der Menge, die dort zu diesem Faden gehört.</summary>
public sealed record WegSchritt(string PostenId, decimal Menge);

/// <summary>Dieselben Coins vom ersten Zugang bis zum Ziel. Der Einstand bleibt über jeden Tausch gleich.</summary>
public sealed record WegFaden(IReadOnlyList<WegSchritt> Schritte, decimal Einstand);

/// <summary>
/// Der vollständige Weg genau der Coins, die in einem Bestand liegen oder mit einem Vorgang weggegangen sind,
/// zurück bis zum ersten Kauf. Andere Coins, die unterwegs im selben Kauf oder Wallet lagen, zählen nicht mit.
/// </summary>
/// <param name="Bloecke">In zeitlicher Reihenfolge.</param>
/// <param name="Faeden">Je Ziel genau ein Faden: Jeder Posten hat höchstens einen Vorgänger, deshalb reißt er nie ab und verzweigt sich nie.</param>
public sealed record Weg(
    IReadOnlyList<WegBlock> Bloecke, IReadOnlyList<WegFluss> Fluesse, IReadOnlyList<WegEnde> Enden, IReadOnlyList<WegFaden> Faeden)
{
    /// <summary>Die Anfänge: Käufe und Zugänge, aus denen alles stammt.</summary>
    public IReadOnlyList<WegBlock> Ursprung => Bloecke.Where(b => b.VorgaengerId is null).ToList();

    /// <summary>
    /// Ein Posten heißt nach dem Weg seiner Coins: „X7/H3“ kam mit X7 aus dem Kauf H3. Eine gespeicherte Zuordnung meint
    /// deshalb immer dieselben Coins. Nehmen sie nach einer anderen Entscheidung einen anderen Weg, gibt es den Namen nicht mehr.
    /// </summary>
    internal static string Kennung(string vorgangId, Posten vorgaenger) => $"{vorgangId}/{vorgaenger.Id}";

    /// <summary>Ob der Posten aus einem früheren entstanden ist, ohne dass dazwischen etwas anderes gewählt wurde.</summary>
    public static bool StammtAus(string postenId, string frueherId)
        => postenId == frueherId || postenId.EndsWith($"/{frueherId}", StringComparison.Ordinal);

    public static Weg ZumBestand(Ergebnis ergebnis, string wallet, string symbol, Topf? topf = null)
        => Zurueck(ergebnis, ergebnis.Bestand
            .Where(p => p.Wallet == wallet && p.Symbol == symbol && (topf is null || p.Topf == topf))
            .Select(p => (p.Id, p.Menge * p.Schwundfaktor)), []);

    /// <summary>Der Weg zu einem Verkauf, einem Tausch, einem Transfer oder einem anderen Abgang.</summary>
    public static Weg ZumVorgang(Ergebnis ergebnis, string vorgangId)
    {
        var bewegungen = ergebnis.Bewegungen.Where(b => b.VorgangId == vorgangId).ToList();
        var ziele = bewegungen.Where(b => b.NachPostenId is not null && b.Art != BewegungArt.Unbelegt).Select(b => (b.NachPostenId!, b.NachMenge));
        var abgaenge = bewegungen.Where(b => b.NachPostenId is null).ToList();
        return Zurueck(
            ergebnis,
            ziele.Concat(abgaenge.Select(b => (b.VonPostenId!, b.VonMenge))),
            abgaenge.Select(b => new WegEnde(b.VonPostenId!, b.VorgangId, b.Zeit, b.Art, b.VonMenge)).ToList());
    }

    private static Weg Zurueck(Ergebnis ergebnis, IEnumerable<(string PostenId, decimal Menge)> ziele, IReadOnlyList<WegEnde> enden)
    {
        var herkunft = ergebnis.Bewegungen.Where(b => b.NachPostenId is not null).ToDictionary(b => b.NachPostenId!);
        var mengen = new Dictionary<string, decimal>();
        var fluesse = new Dictionary<string, WegFluss>();
        var faeden = new List<WegFaden>();

        foreach (var ziel in ziele)
        {
            var (id, menge) = ziel;
            var schritte = new List<WegSchritt>();
            while (true)
            {
                schritte.Add(new WegSchritt(id, menge));
                mengen[id] = mengen.GetValueOrDefault(id) + menge;
                var b = herkunft[id];
                if (b.VonPostenId is null)
                    break;
                var vonMenge = b.VonMenge * menge / b.NachMenge;
                fluesse[id] = fluesse.TryGetValue(id, out var f)
                    ? f with { VonMenge = f.VonMenge + vonMenge, NachMenge = f.NachMenge + menge }
                    : new WegFluss(b.VonPostenId, id, b.VorgangId, b.Art, vonMenge, menge);
                (id, menge) = (b.VonPostenId, vonMenge);
            }

            schritte.Reverse();
            var letzter = ergebnis.Entstanden[ziel.PostenId];
            faeden.Add(new WegFaden(schritte, letzter.Einstand * ziel.Menge / letzter.Menge));
        }

        var bloecke = mengen
            .Select(m =>
            {
                var p = ergebnis.Entstanden[m.Key];
                var b = herkunft[m.Key];
                return new WegBlock(
                    p.Id, p.VorgangId, b.Zeit, b.Art, p.Wallet, p.Symbol, m.Value, p.Einstand * m.Value / p.Menge,
                    p.Topf, Steuerregeln.Tag(p.Angeschafft), p.VorgaengerId);
            })
            .OrderBy(b => b.Zeit).ThenBy(b => b.PostenId, StringComparer.Ordinal)
            .ToList();
        return new Weg(bloecke, fluesse.Values.ToList(), enden, faeden);
    }
}
