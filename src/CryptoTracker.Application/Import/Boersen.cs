namespace CryptoTracker.Application.Import;

/// <summary>Börsen, deren Konto sich direkt abrufen lässt.</summary>
public enum Boerse { Binance, BitcoinDe, Bitpanda }

public static class Boersen
{
    public static string Name(this Boerse boerse) => boerse == Boerse.BitcoinDe ? "bitcoin.de" : boerse.ToString();

    /// <summary>Davor gab es die Börse nicht.</summary>
    public static DateTimeOffset Beginn(this Boerse boerse) => boerse switch
    {
        Boerse.Binance => new(2017, 7, 1, 0, 0, 0, TimeSpan.Zero),
        Boerse.BitcoinDe => new(2011, 8, 1, 0, 0, 0, TimeSpan.Zero),
        _ => new(2014, 10, 1, 0, 0, 0, TimeSpan.Zero)
    };

    /// <summary>Bitpanda gibt nur einen einzigen Schlüssel aus, die anderen einen öffentlichen und einen geheimen.</summary>
    public static bool ZweiSchluessel(this Boerse boerse) => boerse != Boerse.Bitpanda;

    /// <summary>Zu welcher Börse ein Wallet gehört, sagt sein Name.</summary>
    public static Boerse? Erkenne(string anzeige)
        => Enum.GetValues<Boerse>().Where(b => anzeige.Contains(b.Name(), StringComparison.OrdinalIgnoreCase)).Select(b => (Boerse?)b).FirstOrDefault();
}

/// <summary>Ein Leseschlüssel für ein Konto bei einer Börse.</summary>
/// <param name="Schluessel">Der öffentliche Teil; leer, wenn die Börse nur einen Schlüssel ausgibt.</param>
/// <param name="Geheimnis"><c>null</c>, wenn es sich hier nicht mehr öffnen lässt. Verschlüsselt wird es von der Ablage.</param>
public sealed record Boersenzugang(string Schluessel, string? Geheimnis, DateTimeOffset Seit);

public interface IBoersenzugaenge
{
    Boersenzugang? Zugang(string wallet);

    /// <param name="zugang"><c>null</c> entfernt ihn.</param>
    void Merke(string wallet, Boersenzugang? zugang);
}
