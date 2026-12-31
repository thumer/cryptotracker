using System.Text.RegularExpressions;

namespace CryptoTracker.Application;

public enum Kettenseite { Abgang, Zugang }

/// <summary>Eine Überweisung auf der Seite eines Blockexplorers. Öffnen tut ihn nur die Person; die Anwendung ruft ihn nie ab.</summary>
/// <param name="Seite">Nur wenn Abgang und Zugang verschiedene Nummern haben.</param>
public sealed record Kettenlink(string Explorer, string Adresse, Kettenseite? Seite = null);

/// <summary>
/// Macht aus Coin und Transaktionsnummer einen Link. Die Nummer stammt aus einer Datei oder von einer Börse:
/// In die Adresse kommt sie nur, wenn sie als Ganzes das Format des Coins hat, und der Host steht immer hier.
/// </summary>
public static partial class Blockexplorer
{
    /// <returns><c>null</c>, wenn der Coin hier nicht steht oder die Nummer nicht sein Format hat.</returns>
    public static Kettenlink? Finde(string? symbol, string? nummer)
    {
        var n = nummer?.Trim() ?? "";
        return symbol switch
        {
            "BTC" when Hex().IsMatch(n) => new("mempool.space", $"https://mempool.space/de/tx/{n.ToLowerInvariant()}"),
            "LTC" when Hex().IsMatch(n) => new("Litecoin Space", $"https://litecoinspace.org/de/tx/{n.ToLowerInvariant()}"),
            "DASH" when Hex().IsMatch(n) => new("Dash Insight", $"https://insight.dash.org/insight/tx/{n.ToLowerInvariant()}"),
            "XRP" when Hex().IsMatch(n) => new("XRPL Explorer", $"https://livenet.xrpl.org/transactions/{n.ToUpperInvariant()}"),
            // Das Netz ist nicht gespeichert. Liegt die Nummer nicht auf Ethereum, nennt Etherscan das richtige und verlinkt dorthin.
            "ETH" or "USDT" or "USDC" or "BUSD" when HexMit0x().IsMatch(n) => new("Etherscan", $"https://etherscan.io/tx/{n.ToLowerInvariant()}"),
            // BNB liegt fast immer auf der BNB Chain; Blockscan sucht in allen Netzen dieser Art.
            "BNB" when HexMit0x().IsMatch(n) => new("Blockscan", $"https://blockscan.com/tx/{n.ToLowerInvariant()}"),
            // Zwei stillgelegte Netze, die nur noch im Archiv stehen. Die Suche dort findet Nachrichten, Transaktionen und Bündel.
            "IOTA" when Hex().IsMatch(n) => new("IOTA-Archiv", $"https://archive.explorer.iota.org/chrysalis-mainnet/search/{n.ToLowerInvariant()}"),
            "IOTA" when Trytes().IsMatch(n) => new("IOTA-Archiv", $"https://archive.explorer.iota.org/legacy-mainnet/search/{n}"),
            _ => null
        };
    }

    /// <summary>Haben beide Seiten dieselbe Nummer oder nur eine einen Link, genügt einer.</summary>
    public static IReadOnlyList<Kettenlink> Links(string? vonSymbol, string? abgang, string? nachSymbol, string? zugang)
        => (Finde(vonSymbol, abgang), Finde(nachSymbol, zugang)) switch
        {
            ({ } a, { } z) when a.Adresse != z.Adresse => [a with { Seite = Kettenseite.Abgang }, z with { Seite = Kettenseite.Zugang }],
            ({ } a, _) => [a],
            (_, { } z) => [z],
            _ => []
        };

    /// <summary>Eine Angabe wie „Internal transfer 1“: Der Coin hätte einen Explorer, aber das ist keine Nummer aus einer Blockchain.</summary>
    public static bool Intern(string? symbol, string? nummer)
        => symbol is "BTC" or "LTC" or "DASH" or "XRP" or "ETH" or "USDT" or "USDC" or "BUSD" or "BNB" or "IOTA"
           && nummer?.Trim() is { Length: > 0 } n && !Hex().IsMatch(n) && !HexMit0x().IsMatch(n) && !Trytes().IsMatch(n);

    // \z statt $: Vor einem Zeilenumbruch am Ende würde $ auch passen.
    [GeneratedRegex(@"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Hex();

    [GeneratedRegex(@"\A0[xX][0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex HexMit0x();

    [GeneratedRegex(@"\A[A-Z9]{81}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Trytes();
}
