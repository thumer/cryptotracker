using CryptoTracker.Domain;

namespace CryptoTracker.Application.Import;

public enum Standquelle { Eingetragen, Boerse }

/// <summary>Was an einem Tag wirklich in einem Wallet war: abgelesen und eingetragen oder von der Börse selbst genannt.</summary>
/// <param name="Zeit">Wann es festgehalten wurde.</param>
/// <param name="Mengen">Bei <see cref="Standquelle.Boerse"/> alles, was dort liegt; sonst nur, was die Person nachgesehen hat.</param>
public sealed record Standeintrag(
    string Id, string Wallet, DateOnly Tag, DateTimeOffset Zeit, Standquelle Quelle, IReadOnlyDictionary<string, decimal> Mengen, string? Notiz);

/// <param name="Echt"><c>null</c>, wenn dieser Coin nicht nachgesehen wurde.</param>
/// <param name="Berechnet">Was die Anwendung für diesen Zeitpunkt rechnet.</param>
public sealed record Coinvergleich(string Symbol, decimal? Echt, decimal Berechnet, bool Stimmt)
{
    public decimal Unterschied => (Echt ?? Berechnet) - Berechnet;
}

/// <param name="Coins">Abweichungen zuerst, danach was stimmt, zuletzt was nicht nachgesehen wurde.</param>
public sealed record Standansicht(string Id, DateOnly Tag, DateTimeOffset Zeit, Standquelle Quelle, string? Notiz, int Abweichungen, IReadOnlyList<Coinvergleich> Coins);

/// <param name="Boerse">Name der Börse, wenn sie den Stand selbst nennen kann; sonst <c>null</c>.</param>
/// <param name="Staende">Der neueste zuerst.</param>
public sealed record Walletstaende(string Wallet, string Anzeige, string Person, string? Boerse, IReadOnlyList<Standansicht> Staende);

public sealed record Coinmenge(string Symbol, decimal Menge);

/// <summary>Hält geprüfte Stände fest und vergleicht sie mit dem, was die Anwendung rechnet. An den Vorgängen ändert das nichts.</summary>
public sealed class Standdienst(IGrundlagenquelle quelle, IImportablage ablage, TimeProvider uhr)
{
    private const int MeisteCoins = 200, LaengsteNotiz = 500;

    private DateOnly Heute => Steuerregeln.Tag(uhr.GetUtcNow());

    public IReadOnlyList<Walletstaende> Uebersicht()
    {
        var grundlage = quelle.Lade();
        var namen = new Walletnamen(grundlage.Entscheidungen);
        var staende = ablage.Importbuch().Staende.ToLookup(s => s.Wallet);
        var bestaende = new Dictionary<Stichpunkt, ILookup<string, Coinmenge>>();
        return grundlage.Entscheidungen.Wallets.Select(w => new Walletstaende(w.Name, namen.Name(w.Name), w.Person, Boersen.Erkenne(namen.Name(w.Name))?.Name(),
            staende[w.Name].OrderByDescending(s => s.Tag).ThenByDescending(s => s.Zeit).Select(s => Ansicht(s, Bestand(s))).ToList())).ToList();

        // Mehrere Wallets werden oft am selben Tag geprüft; gerechnet wird dann nur einmal.
        IEnumerable<Coinmenge> Bestand(Standeintrag s)
        {
            var bis = Stichpunkt.Fuer(s.Tag, s.Zeit);
            if (!bestaende.TryGetValue(bis, out var alle))
                bestaende[bis] = alle = BestandAm(grundlage, bis);
            return alle[s.Wallet];
        }
    }

    /// <summary>Was die Anwendung für diesen Tag in diesem Wallet rechnet, zum Vergleichen beim Eintragen.</summary>
    public IReadOnlyList<Coinmenge> Berechnet(string wallet, DateOnly tag)
    {
        PruefeWallet(wallet);
        return BestandAm(quelle.Lade(), Stichpunkt.Fuer(tag, uhr.GetUtcNow()))[wallet].OrderBy(c => c.Symbol, StringComparer.Ordinal).ToList();
    }

    public void Merke(string wallet, DateOnly tag, IReadOnlyList<Coinmenge> mengen, string? notiz)
    {
        PruefeWallet(wallet);
        if (tag > Heute)
            throw new Importablehnung("Der Tag liegt in der Zukunft.");
        if (tag.Year < 2009)
            throw new Importablehnung("Vor 2009 gab es noch keine Coins. Bitte den Tag prüfen.");
        var daten = ablage.Zeilen();
        var liste = mengen.Select(m => m with { Symbol = Kuerzel.Lies(m.Symbol, daten) }).ToList();
        if (liste.Count is 0 or > MeisteCoins)
            throw new Importablehnung("Bitte bei mindestens einem Coin eintragen, wie viel wirklich da ist.");
        if (liste.FirstOrDefault(m => !IstKuerzel(m.Symbol)) is { } falsch)
            throw new Importablehnung($"„{falsch.Symbol}“ ist kein Kürzel eines Coins. Richtig wäre zum Beispiel BTC.");
        if (liste.FirstOrDefault(m => Buchungsart.IstGeld(m.Symbol)) is { } geld)
            throw new Importablehnung($"{geld.Symbol} ist Geld und kein Coin. Bitte diese Zeile weglassen.");
        if (liste.FirstOrDefault(m => m.Menge < 0m) is { } negativ)
            throw new Importablehnung($"Die Menge bei {negativ.Symbol} kann nicht unter null liegen.");
        if (liste.GroupBy(m => m.Symbol).FirstOrDefault(g => g.Count() > 1) is { } doppelt)
            throw new Importablehnung($"{doppelt.Key} steht mehrmals in der Liste.");
        var stand = new Standeintrag(Guid.NewGuid().ToString("n"), wallet, tag, uhr.GetUtcNow(), Standquelle.Eingetragen, liste.ToDictionary(m => m.Symbol, m => m.Menge), Notiz(notiz));
        ablage.Aendere(b => b with { Staende = [.. b.Staende, stand] });
    }

    /// <summary>Merkt sich, was die Börse beim Abruf als Bestand nennt. Ein zweiter Abruf am selben Tag ersetzt den ersten; die Notiz bleibt.</summary>
    public void MerkeKontostand(string wallet, IReadOnlyDictionary<string, decimal> kontostand)
    {
        var jetzt = uhr.GetUtcNow();
        var mengen = kontostand.Where(k => !Buchungsart.IstGeld(k.Key)).ToDictionary();
        ablage.Aendere(b =>
        {
            var alt = b.Staende.LastOrDefault(s => s.Wallet == wallet && s.Quelle == Standquelle.Boerse && s.Tag == Steuerregeln.Tag(jetzt));
            var neu = new Standeintrag(alt?.Id ?? Guid.NewGuid().ToString("n"), wallet, Steuerregeln.Tag(jetzt), jetzt, Standquelle.Boerse, mengen, alt?.Notiz);
            return b with { Staende = [.. b.Staende.Where(s => s.Id != neu.Id), neu] };
        });
    }

    public void SetzeNotiz(string id, string? notiz)
    {
        var text = Notiz(notiz);
        if (ablage.Importbuch().Staende.All(s => s.Id != id))
            throw new Importablehnung("Diesen Stand gibt es nicht mehr. Bitte die Seite neu laden.");
        ablage.Aendere(b => b with { Staende = b.Staende.Select(s => s.Id == id ? s with { Notiz = text } : s).ToList() });
    }

    public void Entferne(string id) => ablage.Aendere(b => b with { Staende = b.Staende.Where(s => s.Id != id).ToList() });

    /// <summary>
    /// Kleinste Unterschiede zählen nicht. Außerdem schneiden Anzeigen hintere Stellen ab: 3,14159 am Gerät passt zu 3,141592.
    /// Das gilt nur, wenn der abgeschnittene Teil unter einem Hunderttausendstel der Menge liegt; 0,5 passt nicht zu 0,59.
    /// </summary>
    public static bool Stimmt(decimal echt, decimal berechnet)
    {
        var unterschied = Math.Abs(echt - berechnet);
        if (unterschied <= Math.Max(0.000001m, echt * 0.000001m))
            return true;
        var letzteStelle = 1m;
        for (var i = 0; i < echt.Scale; i++)
            letzteStelle /= 10m;
        return unterschied < letzteStelle && unterschied <= echt * 0.00001m;
    }

    public static bool IstKuerzel(string text) => text.Length is > 0 and <= 15 && text.All(char.IsAsciiLetterOrDigit);

    private static Standansicht Ansicht(Standeintrag s, IEnumerable<Coinmenge> bestand)
    {
        var berechnet = bestand.ToDictionary(c => c.Symbol, c => c.Menge);
        var coins = s.Mengen.Keys.Union(berechnet.Keys).Select(symbol =>
        {
            // Die Börse nennt alles, was da ist; was fehlt, ist dort null.
            decimal? echt = s.Mengen.TryGetValue(symbol, out var m) ? m : s.Quelle == Standquelle.Boerse ? 0m : null;
            var soll = berechnet.GetValueOrDefault(symbol);
            return new Coinvergleich(symbol, echt, soll, echt is { } e && Stimmt(e, soll));
        }).OrderBy(c => c.Echt is null ? 2 : c.Stimmt ? 1 : 0).ThenBy(c => c.Symbol, StringComparer.Ordinal).ToList();
        return new Standansicht(s.Id, s.Tag, s.Zeit, s.Quelle, s.Notiz, coins.Count(c => c.Echt is not null && !c.Stimmt), coins);
    }

    /// <summary>
    /// Bis wann Vorgänge zählen. Ein Stand vom selben Tag gilt bis zu dem Moment, in dem er festgehalten wurde, ein nachgetragener bis zum Ende seines Tages.
    /// </summary>
    private readonly record struct Stichpunkt(DateOnly Tag, DateTimeOffset? Zeit)
    {
        public static Stichpunkt Fuer(DateOnly tag, DateTimeOffset festgehalten) => new(tag, Steuerregeln.Tag(festgehalten) == tag ? festgehalten : null);

        public bool Umfasst(DateTimeOffset zeit) => Zeit is { } bis ? zeit <= bis : Steuerregeln.Tag(zeit) <= Tag;
    }

    private static ILookup<string, Coinmenge> BestandAm(Grundlage g, Stichpunkt bis)
    {
        var vorgaenge = g.Uebernahme.Vorgaenge.Where(v => bis.Umfasst(v.Zeit)).ToList();
        var ergebnis = vorgaenge.Count == g.Uebernahme.Vorgaenge.Count
            ? g.Ergebnis : Bestandsrechner.Berechne(g.Entscheidungen.Wallets, vorgaenge, g.Buch.Zuordnungen());
        return ergebnis.Bestand.Where(p => !Buchungsart.IstGeld(p.Symbol)).GroupBy(p => (p.Wallet, p.Symbol))
            .Select(x => (x.Key.Wallet, Coin: new Coinmenge(x.Key.Symbol, x.Sum(p => p.Menge)))).Where(x => x.Coin.Menge != 0m).ToLookup(x => x.Wallet, x => x.Coin);
    }

    private static string? Notiz(string? text) => text?.Trim() is not { Length: > 0 } t ? null
        : t.Length > LaengsteNotiz ? throw new Importablehnung($"Die Notiz darf höchstens {LaengsteNotiz} Zeichen haben.") : t;

    private void PruefeWallet(string wallet)
    {
        if (quelle.Lade().Entscheidungen.Wallets.All(w => w.Name != wallet))
            throw new Importablehnung("Dieses Wallet gibt es nicht. Bitte die Seite neu laden.");
    }
}
