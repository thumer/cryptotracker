using CryptoTracker.Application.Import;

namespace CryptoTracker.Infrastructure.Import;

/// <summary>
/// Der Kontoauszug von Binance („Transaction History“) nennt jede Veränderung einzeln: Bei einem Kauf stehen Abgang, Zugang
/// und Gebühr in eigenen Zeilen mit derselben Uhrzeit. Hier wird daraus wieder ein Vorgang.
/// </summary>
internal static class Binanceauszug
{
    private sealed record Buchung(DateTimeOffset Zeit, string Art, string Coin, decimal Menge, string? Text)
    {
        public string Kommentar => Text is null || Text == Art ? Art : $"{Art} - {Text}";
    }

    private static readonly HashSet<string> Handelsarten = new(StringComparer.OrdinalIgnoreCase)
    {
        "Buy", "Sell", "Fee", "Transaction Buy", "Transaction Spend", "Transaction Sold", "Transaction Revenue", "Transaction Fee", "Transaction Related",
        "Binance Convert", "Small Assets Exchange BNB", "Large OTC trading", "Auto-Invest Transaction", "ETH 2.0 Staking", "ETH 2.0 Staking Withdrawals", "Buy Crypto With Fiat"
    };

    public static IEnumerable<Fund> Lies(IReadOnlyList<Zeile> zeilen)
    {
        var buchungen = zeilen
            .Select(z => new Buchung(z.Zeit("dateutc", "utctime", "time", "date"), z.Pflicht("operation"), z.Pflicht("coin"), z.Menge("change"), z.Text("remark")))
            .Where(b => b.Menge != 0m).OrderBy(b => b.Zeit).ToList();

        // Die Teile eines Handels stehen manchmal in zwei aufeinanderfolgenden Sekunden.
        foreach (var gruppe in Abgleich.Gruppen(buchungen.Where(b => Handelsarten.Contains(b.Art)), b => b.Zeit, TimeSpan.FromSeconds(1)))
        {
            if (AlsTausch(gruppe) is { } ganz)
                yield return ganz;
            else
                foreach (var sekunde in gruppe.GroupBy(b => b.Zeit))
                    if (AlsTausch(sekunde.ToList()) is { } einer)
                        yield return einer;
                    else
                        foreach (var b in sekunde)
                            yield return Einzeln(b) with { Vorbehalt = "Aus dem Kontoauszug geht nicht hervor, was wofür getauscht wurde. Besser ist die Liste „Trade History“ oder der direkte Abruf." };
        }

        foreach (var b in buchungen.Where(b => !Handelsarten.Contains(b.Art)))
            yield return Einzeln(b);
    }

    /// <summary>Ein Tausch hat genau einen Coin, der geht, und einen, der kommt. Gebühren können dazu in einem dritten Coin anfallen.</summary>
    private static Fund? AlsTausch(List<Buchung> buchungen)
    {
        static bool IstGebuehr(Buchung b) => b.Art.EndsWith("Fee", StringComparison.OrdinalIgnoreCase);
        var summen = buchungen.Where(b => !IstGebuehr(b)).GroupBy(b => b.Coin).Select(g => (Coin: g.Key, Menge: g.Sum(b => b.Menge))).Where(s => s.Menge != 0m).ToList();
        if (summen.Count != 2 || summen.Count(s => s.Menge < 0m) != 1)
            return null;
        var (von, nach) = (summen.Single(s => s.Menge < 0m), summen.Single(s => s.Menge > 0m));
        return Fund.Tausch(buchungen[0].Zeit, von.Coin, -von.Menge, nach.Coin, nach.Menge, buchungen.Where(IstGebuehr).Select(b => (b.Coin, -b.Menge)));
    }

    private static Fund Einzeln(Buchung b)
    {
        if (Buchungsart.IstGeld(b.Coin))
            return Bewegung(b) with { Ausgelassen = "Geld auf dem Börsenkonto; es zählt erst beim Kauf." };
        if (IstUmbuchung(b.Art))
            return Bewegung(b) with { Ausgelassen = $"Nur innerhalb von Binance umgebucht ({b.Art})." };
        return b.Art.StartsWith("Withdraw", StringComparison.OrdinalIgnoreCase)
            ? Bewegung(b) with { Vorbehalt = "Der Kontoauszug nennt die Netzwerkgebühr nicht getrennt. Bitte zusätzlich die Liste der Auszahlungen einlesen." }
            : Bewegung(b);
    }

    private static Fund Bewegung(Buchung b)
    {
        var text = b.Art.Equals("Deposit", StringComparison.OrdinalIgnoreCase) || b.Art.StartsWith("Withdraw", StringComparison.OrdinalIgnoreCase) ? null : b.Kommentar;
        return b.Menge > 0m
            ? Fund.Ein(b.Zeit, b.Coin, b.Menge, null, text, Buchungsart.Zugang(b.Art))
            : Fund.Aus(b.Zeit, b.Coin, -b.Menge, 0m, null, text);
    }

    private static bool IstUmbuchung(string art)
    {
        bool Hat(string wort) => art.Contains(wort, StringComparison.OrdinalIgnoreCase);
        return Hat("transfer between") || Hat("subscription") || (Hat("redemption") && !Hat("token swap")) || Hat("staking purchase") || Hat("savings purchase")
               || (Hat("transfer") && (Hat("main account") || Hat("funding wallet") || Hat("spot account")));
    }
}
