namespace CryptoTracker.Application.Import;

/// <summary>Ein Leseschlüssel für ein Binance-Konto.</summary>
/// <param name="Geheimnis"><c>null</c>, wenn es sich hier nicht mehr öffnen lässt. Verschlüsselt wird es von der Ablage.</param>
public sealed record Binancezugang(string Schluessel, string? Geheimnis, DateTimeOffset Seit);

public interface IBinancezugaenge
{
    Binancezugang? Zugang(string wallet);

    /// <param name="zugang"><c>null</c> entfernt ihn.</param>
    void Merke(string wallet, Binancezugang? zugang);
}
