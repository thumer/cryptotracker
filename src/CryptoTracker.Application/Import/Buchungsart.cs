using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application.Import;

/// <summary>Leitet aus dem Text der Börse ab, was ein Zugang war. Was nicht eindeutig ist, bleibt offen.</summary>
public static class Buchungsart
{
    private static readonly HashSet<string> Waehrungen = ["EUR", "USD", "CHF", "GBP", "PLN", "CZK", "TRY"];

    /// <summary>Echtes Geld auf einem Börsenkonto; es zählt erst, wenn damit gekauft wird.</summary>
    public static bool IstGeld(string coin) => Waehrungen.Contains(coin);

    /// <summary>
    /// Airdrop, Hardfork und Staking haben beim Zugang keine Einkünfte und Kosten von null (§ 27b Abs. 2 EStG).
    /// Zinsen für überlassene Coins sind laufende Einkünfte. Belohnungen aus gebundenen Sparprodukten können beides sein.
    /// </summary>
    public static Einstufung? Zugang(string text)
    {
        bool Hat(params string[] worte) => worte.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (Hat("token swap", "redenomination", "rebranding", "locked", "referral", "commission", "cashback"))
            return null;
        if (Hat("interest", "lending", "savings", "simple earn flexible"))
            return Einstufung.LaufendeEinkunft;
        return Hat("staking", "airdrop", "distribution", "launchpool", "megadrop", "hodler", "asset - transfer", "initialisierung", "fork")
            ? Einstufung.OhneKosten
            : null;
    }
}
