using CryptoTracker.Domain.Uebernahme;

namespace CryptoTracker.Application.Import;

/// <summary>
/// Kürzel stehen groß, außer die Daten führen den Coin schon anders. Eine zweite Schreibweise wäre für die Anwendung ein zweiter Coin.
/// </summary>
public static class Kuerzel
{
    public static string Lies(string? text, Daten daten)
    {
        var kuerzel = text?.Trim() ?? "";
        var bekannt = daten.Handel.SelectMany(h => new[] { h.VonSymbol, h.NachSymbol }).Concat(daten.Transaktionen.Select(t => t.Symbol))
            .Where(s => string.Equals(s, kuerzel, StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        return bekannt.Contains(kuerzel) ? kuerzel : bekannt.FirstOrDefault() ?? kuerzel.ToUpperInvariant();
    }
}
