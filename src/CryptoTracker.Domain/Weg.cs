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
/// <param name="Ende"><c>null</c>, wenn die Coins am Ende noch da sind.</param>
public sealed record WegFaden(IReadOnlyList<WegSchritt> Schritte, decimal Einstand, WegEnde? Ende = null);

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
            .Select(p => (p.Id, p.Menge * p.Schwundfaktor, (WegEnde?)null)));

    /// <summary>Der Weg zu einem Verkauf, einem Tausch, einem Transfer oder einem anderen Abgang.</summary>
    public static Weg ZumVorgang(Ergebnis ergebnis, string vorgangId)
    {
        var bewegungen = ergebnis.Bewegungen.Where(b => b.VorgangId == vorgangId).ToList();
        return Zurueck(ergebnis, Entstanden(bewegungen).Select(b => (b.NachPostenId!, b.NachMenge, (WegEnde?)null))
            .Concat(bewegungen.Where(b => b.NachPostenId is null).Select(Abgegangen)));
    }

    /// <summary>
    /// Derselbe Weg, aber über den Vorgang hinaus bis heute: Jeder Faden endet dort, wo die Coins jetzt liegen
    /// oder wo sie verkauft, bezahlt oder verloren wurden.
    /// </summary>
    public static Weg DurchVorgang(Ergebnis ergebnis, string vorgangId)
    {
        var bewegungen = ergebnis.Bewegungen.Where(b => b.VorgangId == vorgangId).ToList();
        return BisHeute(ergebnis, Entstanden(bewegungen).Select(b => b.NachPostenId!), bewegungen.Where(b => b.NachPostenId is null).Select(Abgegangen));
    }

    /// <summary>
    /// Der ganze Weg aller Coins, die je in diesem Wallet lagen, vom ersten Kauf bis heute. Coins, die mehrmals hier waren,
    /// ergeben trotzdem nur einen Faden.
    /// </summary>
    public static Weg DurchWallet(Ergebnis ergebnis, string wallet, string symbol)
        => BisHeute(ergebnis, ergebnis.Entstanden.Values.Where(p => p.Wallet == wallet && p.Symbol == symbol).Select(p => p.Id), []);

    private static Weg BisHeute(Ergebnis ergebnis, IEnumerable<string> ab, IEnumerable<(string PostenId, decimal Menge, WegEnde? Ende)> schonAmEnde)
    {
        var weiter = ergebnis.Bewegungen.Where(b => b.VonPostenId is not null).ToLookup(b => b.VonPostenId!);
        var bestand = ergebnis.Bestand.ToLookup(p => p.Id);
        var ziele = schonAmEnde.ToList();
        var offen = new Queue<string>(ab);
        var gesehen = new HashSet<string>();
        while (offen.TryDequeue(out var id))
        {
            if (!gesehen.Add(id))
                continue;
            ziele.AddRange(bestand[id].Select(p => (p.Id, p.Menge * p.Schwundfaktor, (WegEnde?)null)));
            foreach (var b in weiter[id])
                if (b.NachPostenId is { } nach)
                    offen.Enqueue(nach);
                else
                    ziele.Add(Abgegangen(b));
        }
        return Zurueck(ergebnis, ziele);
    }

    /// <summary>Ohne die Posten, die nur einen Fehlbestand dieses Vorgangs auffüllen: Sie sind im selben Augenblick wieder weg.</summary>
    private static IEnumerable<Bewegung> Entstanden(IEnumerable<Bewegung> bewegungen) => bewegungen.Where(b => b.NachPostenId is not null && b.Art != BewegungArt.Unbelegt);

    private static (string PostenId, decimal Menge, WegEnde? Ende) Abgegangen(Bewegung b)
        => (b.VonPostenId!, b.VonMenge, new WegEnde(b.VonPostenId!, b.VorgangId, b.Zeit, b.Art, b.VonMenge));

    private static Weg Zurueck(Ergebnis ergebnis, IEnumerable<(string PostenId, decimal Menge, WegEnde? Ende)> ziele)
    {
        var herkunft = ergebnis.Bewegungen.Where(b => b.NachPostenId is not null).ToDictionary(b => b.NachPostenId!);
        var mengen = new Dictionary<string, decimal>();
        var fluesse = new Dictionary<string, WegFluss>();
        var faeden = new List<WegFaden>();

        foreach (var ziel in ziele)
        {
            var (id, menge, _) = ziel;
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
            faeden.Add(new WegFaden(schritte, letzter.Einstand * ziel.Menge / letzter.Menge, ziel.Ende));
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
        return new Weg(bloecke, fluesse.Values.ToList(), faeden.Select(f => f.Ende).OfType<WegEnde>().ToList(), faeden);
    }
}
