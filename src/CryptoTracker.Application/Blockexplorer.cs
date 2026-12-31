using System.Text.RegularExpressions;
using CryptoTracker.Domain;

namespace CryptoTracker.Application;

public enum Kettenseite { Abgang, Zugang }

/// <summary>Eine Überweisung auf der Seite eines Blockexplorers. Öffnen tut ihn nur die Person; die Anwendung ruft ihn nie ab.</summary>
/// <param name="Seite">Nur wenn Abgang und Zugang verschiedene Nummern haben.</param>
public sealed record Kettenlink(string Explorer, string Adresse, Kettenseite? Seite = null);

/// <param name="Link"><c>null</c>, wenn es zu diesem Coin keinen Explorer gibt oder die Adresse nicht sein Format hat.</param>
public sealed record Empfaenger(string Adresse, Kettenlink? Link);

/// <summary>Was zu einer Buchung zum Nachsehen da ist. Der Assistent bekommt nichts davon.</summary>
public sealed record Buchungsangabe(string? Notiz, IReadOnlyList<Kettenlink> Links, Empfaenger? Empfaenger);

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

    /// <summary>Die Seite der Adresse, an die Coins gingen. Dort stehen alle ihre Überweisungen und was heute noch da ist.</summary>
    public static Empfaenger? Empfaenger(string? symbol, string? adresse)
    {
        if (adresse?.Trim() is not { Length: > 0 } a)
            return null;
        return new(a, symbol switch
        {
            "BTC" when Btc().IsMatch(a) => new("mempool.space", $"https://mempool.space/de/address/{a}"),
            "LTC" when Ltc().IsMatch(a) => new("Litecoin Space", $"https://litecoinspace.org/de/address/{a}"),
            "DASH" when Dash().IsMatch(a) => new("Dash Insight", $"https://insight.dash.org/insight/address/{a}"),
            "XRP" when Xrp().IsMatch(a) => new("XRPL Explorer", $"https://livenet.xrpl.org/accounts/{a}"),
            "ETH" or "USDT" or "USDC" or "BUSD" when Evm().IsMatch(a) => new("Etherscan", $"https://etherscan.io/address/{a}"),
            "BNB" when Evm().IsMatch(a) => new("Blockscan", $"https://blockscan.com/address/{a}"),
            "IOTA" when IotaNeu().IsMatch(a) => new("IOTA-Archiv", $"https://archive.explorer.iota.org/chrysalis-mainnet/search/{a}"),
            "IOTA" when IotaAlt().IsMatch(a) => new("IOTA-Archiv", $"https://archive.explorer.iota.org/legacy-mainnet/search/{a}"),
            _ => null
        });
    }

    public static Buchungsangabe Fuer(Vorgang vorgang)
    {
        var (von, nach) = Symbole(vorgang);
        return new(Vorgangsliste.Lesbar(vorgang.Notiz), Links(von, vorgang.AbgangNummer, nach, vorgang.ZugangNummer), Empfaenger(nach ?? von, vorgang.Adresse));
    }

    private static (string? Von, string? Nach) Symbole(Vorgang vorgang) => vorgang switch
    {
        Kauf k => (null, k.Symbol),
        Verkauf v => (v.Symbol, null),
        Tausch t => (t.Symbol, t.NachSymbol),
        Transfer t => (t.Symbol, t.Symbol),
        Zugang z => (null, z.Symbol),
        Abgang a => (a.Symbol, null),
        _ => (null, null)
    };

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

    // Base58 kennt 0, O, I und l nicht, Bech32 kein 1, b, i und o.
    [GeneratedRegex(@"\A(?:[13][1-9A-HJ-NP-Za-km-z]{25,34}|bc1[02-9ac-hj-np-z]{11,71})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Btc();

    [GeneratedRegex(@"\A(?:[LM3][1-9A-HJ-NP-Za-km-z]{25,34}|ltc1[02-9ac-hj-np-z]{11,71})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Ltc();

    [GeneratedRegex(@"\A[X7][1-9A-HJ-NP-Za-km-z]{33}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Dash();

    [GeneratedRegex(@"\Ar[1-9A-HJ-NP-Za-km-z]{24,34}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Xrp();

    [GeneratedRegex(@"\A0x[0-9a-fA-F]{40}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Evm();

    [GeneratedRegex(@"\Aiota1[02-9ac-hj-np-z]{59}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IotaNeu();

    [GeneratedRegex(@"\A(?:[A-Z9]{81}|[A-Z9]{90})\z", RegexOptions.CultureInvariant)]
    private static partial Regex IotaAlt();
}
