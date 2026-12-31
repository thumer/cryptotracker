namespace CryptoTracker.Domain;

public enum Topf
{
    /// <summary>Angeschafft bis 28.2.2021.</summary>
    Altbestand,
    /// <summary>Angeschafft ab 1.3.2021.</summary>
    Neubestand
}

/// <param name="Vorrang">Topf, der bei einem Transfer in dieses Wallet zuerst entnommen wird, etwa bei einem eigenen Wallet für den Altbestand.</param>
public sealed record Wallet(string Name, string Person, Topf? Vorrang = null);

/// <summary>Etwas, das den Bestand ändert. Mengen sind immer positiv.</summary>
public abstract record Vorgang(string Id, DateTimeOffset Zeit)
{
    public string? Notiz { get; init; }

    /// <summary>Transaktionsnummer laut Import, wo die Coins weggingen. Gerechnet wird damit nichts.</summary>
    public string? AbgangNummer { get; init; }

    /// <summary>Transaktionsnummer laut Import, wo die Coins ankamen; bei einer direkten Überweisung dieselbe.</summary>
    public string? ZugangNummer { get; init; }

    /// <summary>Adresse in der Blockchain, an die die Coins laut Import gingen. Gerechnet wird damit nichts.</summary>
    public string? Adresse { get; init; }
}

/// <summary>Kauf mit Euro. Die Kosten enthalten die Kaufgebühr.</summary>
public sealed record Kauf(string Id, DateTimeOffset Zeit, string Wallet, string Symbol, decimal Menge, decimal KostenEur)
    : Vorgang(Id, Zeit);

/// <summary>Verkauf gegen Euro oder Bezahlen mit Coins. Der Erlös ist um die Verkaufsgebühr vermindert.</summary>
public sealed record Verkauf(string Id, DateTimeOffset Zeit, string Wallet, string Symbol, decimal Menge, decimal? ErloesEur)
    : Vorgang(Id, Zeit)
{
    /// <summary>Bezahlt statt verkauft; steuerlich dasselbe, in der Übersicht ein Kleinbetrag.</summary>
    public bool Zahlung { get; init; }

    /// <summary>Die Börse hat Kapitalertragsteuer abgezogen.</summary>
    public bool KestAbgezogen { get; init; }
}

/// <summary>Tausch Coin gegen Coin. Der Marktwert ist nur nötig, wo der Tausch als Verkauf und Neukauf gilt.</summary>
public sealed record Tausch(
    string Id, DateTimeOffset Zeit, string Wallet, string Symbol, decimal Menge, string NachSymbol, decimal NachMenge, decimal? MarktwertEur)
    : Vorgang(Id, Zeit)
{
    /// <summary>Die Börse hat denselben Coin umbenannt oder umgestellt; Datum, Topf und Kosten bleiben.</summary>
    public bool Umstellung { get; init; }
}

/// <summary>Transfer zwischen zwei Wallets. Die Differenz der Mengen ist die Netzwerkgebühr.</summary>
public sealed record Transfer(
    string Id, DateTimeOffset Zeit, string VonWallet, string Symbol, decimal Menge, string NachWallet, decimal NachMenge)
    : Vorgang(Id, Zeit)
{
    /// <summary>Die Coins gehörten der empfangenden Person schon vorher und lagen nur im fremden Wallet; keine Schenkung.</summary>
    public bool Treuhand { get; init; }
}

public enum ZugangArt
{
    /// <summary>Airdrop, Staking, Bounty oder Hardfork: Anschaffungskosten null, keine Steuer beim Zufluss.</summary>
    OhneKosten,
    /// <summary>Lending oder Mining: laufende Einkünfte, der Wert ist zugleich Anschaffungskosten.</summary>
    LaufendeEinkunft,
    /// <summary>Herkunft nicht belegt.</summary>
    Unbelegt
}

public sealed record Zugang(string Id, DateTimeOffset Zeit, string Wallet, string Symbol, decimal Menge, ZugangArt Art, decimal? WertEur = null)
    : Vorgang(Id, Zeit);

public enum AbgangArt
{
    /// <summary>Verbleib nicht belegt; es wird kein Verlust angesetzt.</summary>
    Unbekannt,
    /// <summary>Unentgeltlich an eine Person außerhalb der Anwendung.</summary>
    Geschenk,
    /// <summary>Handelsgebühr, die in einem anderen Coin bezahlt wurde; steuerlich unbeachtlich.</summary>
    Gebuehr,
    /// <summary>Gestohlen, eingezogen oder wertlos geworden; es wird kein Verlust angesetzt.</summary>
    Verloren,
    /// <summary>Menge geht verloren, die Anschaffungskosten bleiben bei den übrigen Coins (technischer Fehltausch).</summary>
    Schwund
}

public sealed record Abgang(string Id, DateTimeOffset Zeit, string Wallet, string Symbol, decimal Menge, AbgangArt Art)
    : Vorgang(Id, Zeit);

/// <summary>Von einer Person festgelegt: Aus diesem Posten geht diese Menge.</summary>
public sealed record Zuordnung(string PostenId, decimal Menge);
