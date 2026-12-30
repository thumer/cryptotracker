namespace CryptoTracker.Domain;

/// <summary>Eine Menge eines Coins aus genau einem Zugang.</summary>
/// <param name="Angeschafft">Steuerlicher Anschaffungszeitpunkt.</param>
/// <param name="Anschaffungskosten">Steuerliche Kosten; <c>null</c>, solange ein nötiger Kurs fehlt.</param>
/// <param name="Einstand">Ursprünglich eingesetzte Euro. Laufen über jeden Tausch weiter und zeigen die Herkunft, nicht die Steuer.</param>
/// <param name="Id">Nennt den ganzen Weg der Coins, siehe <see cref="Weg.Kennung"/>.</param>
/// <param name="VorgaengerId">Posten, aus dem dieser entstanden ist; <c>null</c> beim ersten Zugang.</param>
public sealed record Posten(
    string Id, string Wallet, string Symbol, decimal Menge, Topf Topf, DateTimeOffset Angeschafft,
    decimal? Anschaffungskosten, decimal Einstand, string VorgangId, string? VorgaengerId)
{
    /// <summary>Menge bei der Entstehung je heutiger Einheit; über 1 nur nach einem Schwund.</summary>
    internal decimal Schwundfaktor { get; init; } = 1m;

    internal Posten Teil(decimal menge) => this with
    {
        Menge = menge,
        Anschaffungskosten = Anschaffungskosten * menge / Menge,
        Einstand = Einstand * menge / Menge
    };

    internal Posten Ohne(Posten teil) => this with
    {
        Menge = Menge - teil.Menge,
        Anschaffungskosten = Anschaffungskosten - teil.Anschaffungskosten,
        Einstand = Einstand - teil.Einstand
    };
}

public enum Behandlung
{
    /// <summary>§ 27b EStG, 27,5 %.</summary>
    Kryptoeinkunft,
    /// <summary>§ 31 EStG, innerhalb eines Jahres.</summary>
    Spekulation,
    Steuerfrei
}

public enum RealisierungArt { Verkauf, Zahlung, Tausch }

public sealed record Realisierung(
    string VorgangId, string PostenId, string Person, string Wallet, DateOnly Tag, RealisierungArt Art, string Symbol, decimal Menge,
    Topf Topf, DateOnly Angeschafft, decimal? Erloes, decimal? Anschaffungskosten, Behandlung Behandlung, bool KestAbgezogen)
{
    public decimal? Gewinn => Erloes - Anschaffungskosten;
}

public sealed record LaufendeEinkunft(string VorgangId, string Person, DateOnly Tag, string Symbol, decimal Menge, decimal? Wert);

public enum BewegungArt { Kauf, Zugang, Unbelegt, Tausch, Transfer, Verkauf, Zahlung, Abgang }

/// <summary>Ein Stück Weg: Aus welchem Posten wurde welcher. Grundlage des Flussbilds.</summary>
/// <param name="VonMenge">Entnommene Menge, gerechnet in Einheiten des Vorgängers bei dessen Entstehung.</param>
public sealed record Bewegung(
    string VorgangId, DateTimeOffset Zeit, BewegungArt Art, string? VonPostenId, decimal VonMenge, string? NachPostenId, decimal NachMenge);

/// <summary>Coins gehen an eine andere Person; Kaufdatum und Kosten gehen mit.</summary>
/// <param name="Treuhand">Die Coins gehörten ihr schon vorher; sonst ist es eine unentgeltliche Übertragung.</param>
public sealed record Uebergabe(string VorgangId, DateOnly Tag, string VonPerson, string AnPerson, string Symbol, decimal Menge, Topf Topf, bool Treuhand);

public enum HinweisCode
{
    /// <summary>Es geht mehr hinaus, als da ist.</summary>
    BestandReichtNicht,
    /// <summary>Die Standardregel musste auf den Altbestand zugreifen.</summary>
    AltbestandVerwendet,
    /// <summary>Ein Marktwert fehlt, das Ergebnis ist unvollständig.</summary>
    KursFehlt,
    /// <summary>Eine Zuordnung passt nicht mehr zum Bestand.</summary>
    ZuordnungPasstNicht,
    HerkunftUnbelegt,
    VerbleibUnbekannt
}

public sealed record Hinweis(HinweisCode Code, string VorgangId, DateTimeOffset Zeit, string Wallet, string Symbol, decimal Menge);

/// <summary>Was bei einem Abgang da war und was davon genommen wurde; Grundlage für eine andere Zuordnung.</summary>
/// <param name="Zuerst">Der Topf, den die Standardregel bevorzugt.</param>
/// <param name="Verfuegbar">Alle Posten dieses Coins in diesem Wallet unmittelbar davor.</param>
public sealed record Entnahmelage(
    string Wallet, string Symbol, decimal Menge, Topf Zuerst, IReadOnlyList<Posten> Verfuegbar, IReadOnlyList<Posten> Genommen, decimal Fehlmenge);

/// <param name="Entstanden">Jeder Posten, den es je gab, im Zustand bei seiner Entstehung.</param>
/// <param name="Entnahmen">Je Vorgang, der Coins aus einem Wallet nimmt.</param>
public sealed record Ergebnis(
    IReadOnlyList<Posten> Bestand,
    IReadOnlyList<Realisierung> Realisierungen,
    IReadOnlyList<LaufendeEinkunft> LaufendeEinkuenfte,
    IReadOnlyList<Bewegung> Bewegungen,
    IReadOnlyDictionary<string, Posten> Entstanden,
    IReadOnlyList<Uebergabe> Uebergaben,
    IReadOnlyList<Hinweis> Hinweise,
    IReadOnlyDictionary<string, Entnahmelage> Entnahmen);
