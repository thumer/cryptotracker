using CryptoTracker.Domain;

namespace CryptoTracker.Application.Assistent;

public enum Auffaelligkeitsart
{
    /// <summary>Zweimal dasselbe innerhalb einer Stunde.</summary>
    VielleichtDoppelt,
    /// <summary>Der Preis je Coin weicht stark von anderen Vorgängen dieser Tage ab.</summary>
    UngewoehnlicherKurs,
    /// <summary>Es ging etwas weg, wovon nichts erfasst war.</summary>
    AbgangOhneBestand,
    /// <summary>Für eine Veräußerung oder Einkunft fehlt der Wert in Euro.</summary>
    WertFehlt
}

public sealed record Auffaelligkeit(Auffaelligkeitsart Art, IReadOnlyList<string> Vorgaenge, DateOnly Tag, string Person, string Wallet, string Text);

/// <summary>Feste Regeln, die nach Fehlern in den Daten suchen. Ein Fund ist ein Verdacht und noch kein Fehler.</summary>
public static class Plausibilitaet
{
    /// <summary>Darunter verzerren Rundung und Gebühren den Preis je Coin.</summary>
    private const decimal KleinsterWert = 20m;
    private const decimal Abweichung = 1.5m;

    public static IReadOnlyList<Auffaelligkeit> Pruefe(IReadOnlyList<Vorgangszeile> zeilen)
        => [.. Doppelte(zeilen).Concat(Kurse(zeilen)).Concat(OhneBestand(zeilen)).Concat(OhneWert(zeilen)).OrderBy(a => a.Tag)];

    private static IEnumerable<Auffaelligkeit> Doppelte(IReadOnlyList<Vorgangszeile> zeilen)
    {
        foreach (var gruppe in zeilen.Where(z => z.Art != Vorgangsart.Gebuehr)
                     .GroupBy(z => (z.Person, z.Walletname, z.NachPerson, z.NachWalletname, z.Art, z.VonSymbol, z.VonMenge, z.NachSymbol, z.NachMenge)))
        {
            var sortiert = gruppe.OrderBy(z => z.Zeit).ToList();
            for (var i = 1; i < sortiert.Count; i++)
                if (sortiert[i].Zeit - sortiert[i - 1].Zeit <= TimeSpan.FromHours(1))
                    yield return Fund(Auffaelligkeitsart.VielleichtDoppelt, sortiert[i], "Gleiche Art und gleiche Menge innerhalb einer Stunde.", sortiert[i - 1].Id);
        }
    }

    private static IEnumerable<Auffaelligkeit> Kurse(IReadOnlyList<Vorgangszeile> zeilen)
    {
        var preise = zeilen.Where(z => z.WertEur >= KleinsterWert).SelectMany(z => new[] { (z, Symbol: z.VonSymbol, Menge: z.VonMenge), (z, Symbol: z.NachSymbol, Menge: z.NachMenge) })
            .Where(x => x.Symbol is not null && x.Menge > 0m && x.z.Art is Vorgangsart.Kauf or Vorgangsart.Verkauf or Vorgangsart.Zahlung or Vorgangsart.Tausch)
            .Select(x => (Zeile: x.z, x.Symbol, Preis: x.z.WertEur!.Value / x.Menge!.Value)).ToLookup(x => x.Symbol!);
        foreach (var coin in preise)
            foreach (var x in coin)
            {
                var andere = coin.Where(y => y.Zeile.Id != x.Zeile.Id && Math.Abs(y.Zeile.Tag.DayNumber - x.Zeile.Tag.DayNumber) <= 3).Select(y => y.Preis).Order().ToList();
                if (andere.Count == 0)
                    continue;
                // Bei gerader Anzahl gibt es zwei mittlere Preise; auffällig ist erst, was von beiden abweicht.
                var (unten, oben) = (andere[(andere.Count - 1) / 2], andere[andere.Count / 2]);
                var ueblich = x.Preis > oben ? oben : unten;
                if (x.Preis > oben * Abweichung || x.Preis * Abweichung < unten)
                    yield return Fund(Auffaelligkeitsart.UngewoehnlicherKurs, x.Zeile, $"{coin.Key} zu {x.Preis:0.######} € je Stück; andere Vorgänge dieser Tage liegen bei {ueblich:0.######} €.");
            }
    }

    private static IEnumerable<Auffaelligkeit> OhneBestand(IReadOnlyList<Vorgangszeile> zeilen)
        => zeilen.Where(z => z.OhneWahl == OhneWahl.NichtsErfasst)
            .Select(z => Fund(Auffaelligkeitsart.AbgangOhneBestand, z, $"Vor diesem Abgang war kein {z.VonSymbol} in diesem Wallet erfasst. Davor fehlt wahrscheinlich ein Eingang."));

    private static IEnumerable<Auffaelligkeit> OhneWert(IReadOnlyList<Vorgangszeile> zeilen)
        => zeilen.Where(z => z.WertEur is null && (z.Steuerpflichtig || z.Art is Vorgangsart.Verkauf or Vorgangsart.Zahlung or Vorgangsart.LaufendeEinkunft))
            .Select(z => Fund(Auffaelligkeitsart.WertFehlt, z, "Der Wert in Euro fehlt, deshalb steht das Ergebnis nicht fest."));

    private static Auffaelligkeit Fund(Auffaelligkeitsart art, Vorgangszeile z, string text, params string[] weitere) => new(art, [.. weitere, z.Id], z.Tag, z.Person, z.Walletname, text);
}
