namespace CryptoTracker.Domain.Uebernahme;

/// <summary>Ein Handel aus der bisherigen Datenbank: beide Zeilen (Verkauf und Kauf) zusammengefasst.</summary>
/// <param name="VonGebuehr">Gebühr im abgegebenen Coin, zusätzlich zur Menge abgegangen.</param>
/// <param name="NachGebuehr">Gebühr im erhaltenen Coin, in der Menge noch enthalten.</param>
/// <param name="FremdGebuehr">Gebühr in einem dritten Coin.</param>
/// <param name="Notiz">Nur bei einer berichtigten Menge: was in der Liste stand und warum es anders zählt.</param>
public sealed record Handelszeile(
    int Id, DateTimeOffset Zeit, string Wallet, string VonSymbol, decimal VonMenge, decimal VonGebuehr,
    string NachSymbol, decimal NachMenge, decimal NachGebuehr, string? FremdSymbol = null, decimal FremdGebuehr = 0m, string? Notiz = null);

/// <summary>Ein- oder Ausgang; die Menge ist brutto, also samt Gebühr.</summary>
/// <param name="Adresse">Wohin die Coins gingen, auch bei einem Eingang: Dort nennen die Börsen ihre eigene Einzahlungsadresse.</param>
/// <param name="Einstufung">Beim Einlesen aus dem Text der Börse erkannt. Eine Entscheidung der Person geht vor.</param>
public sealed record Transaktionszeile(
    int Id, DateTimeOffset Zeit, string Wallet, bool Eingang, string Symbol, decimal Menge, decimal Gebuehr,
    string? TransactionId = null, int? GegenId = null, string? Kommentar = null, Einstufung? Einstufung = null, string? Adresse = null)
{
    public decimal Netto => Menge - Gebuehr;
}

public enum Einstufung { Zahlung, Geschenk, Verloren, Unbekannt, OhneKosten, LaufendeEinkunft, Unbelegt, Ignorieren, Gebuehr }

/// <summary>Ein Abgang und ein Zugang, mit denen die Börse einen Coin ersetzt hat.</summary>
/// <param name="GleicherCoin">Nur umbenannt oder umgestellt: Datum, Topf und Kosten bleiben. Sonst ist es ein Tausch.</param>
public sealed record Umstellung(int AbgangId, int ZugangId, bool GleicherCoin);

/// <summary>Regel nach dem Beginn des Kommentars; die erste passende gilt.</summary>
public sealed record Kommentarregel(string Beginn, bool Eingang, Einstufung Einstufung);

/// <summary>
/// Was die Daten allein nicht hergeben und eine Person festlegt. Liegt außerhalb des Repositorys.
/// </summary>
public sealed record Entscheidungen
{
    public IReadOnlyList<Wallet> Wallets { get; init; } = [];
    /// <summary>Wallets, deren Zeiten als österreichische Ortszeit statt UTC gespeichert sind.</summary>
    public IReadOnlyList<string> Ortszeit { get; init; } = [];
    /// <summary>Wallets, deren Handel nur mit dem Tag erfasst ist; er zählt am Ende des Tages, nach den Eingängen.</summary>
    public IReadOnlyList<string> NurTag { get; init; } = [];
    /// <summary>Fehltausch: Handel zwischen diesem Coin und seinem Gegenstück zählt nicht, nur die verlorene Menge.</summary>
    public IReadOnlyDictionary<string, string> Fehltausch { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<Umstellung> Umstellungen { get; init; } = [];
    /// <summary>Wallets, bei deren Eingängen die Netzwerkgebühr doppelt abgezogen wurde; angekommen ist der Abgang minus eine Gebühr.</summary>
    public IReadOnlyList<string> GebuehrDoppelt { get; init; } = [];
    /// <summary>Abgänge an eine andere Person, der die Coins schon vorher gehörten.</summary>
    public IReadOnlyList<int> Treuhand { get; init; } = [];
    /// <summary>Ein- und Ausgänge, deren Gegenseite ein Wallet ohne eigene Daten ist.</summary>
    public IReadOnlyDictionary<int, string> Gegenwallet { get; init; } = new Dictionary<int, string>();
    public IReadOnlyDictionary<int, Einstufung> Einstufungen { get; init; } = new Dictionary<int, Einstufung>();
    public IReadOnlyList<Kommentarregel> Regeln { get; init; } = [];
    /// <summary>Lesbare Namen der Wallets für die Oberfläche; ohne Eintrag gilt der Name aus der Datenbank.</summary>
    public IReadOnlyDictionary<string, string> Walletnamen { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<OffenerPunkt> OffenePunkte { get; init; } = [];
    public IReadOnlyList<OffenerPunkt> ErledigtePunkte { get; init; } = [];
}

/// <summary>Von einer Person notiert: Das fehlt noch oder ist zu entscheiden.</summary>
public sealed record OffenerPunkt(string Titel, string Text);

public enum VerknuepftDurch { Datenbank, TransactionId, MengeUndZeit }

public sealed record Verknuepfung(int AbgangId, int ZugangId, VerknuepftDurch Durch, TimeSpan Abstand, decimal Unterschied);

/// <summary>Eine Bewegung, die sich nicht von selbst einordnen lässt.</summary>
public sealed record Klaerfall(Transaktionszeile Zeile);

public sealed record Uebernahmeergebnis(
    IReadOnlyList<Vorgang> Vorgaenge, IReadOnlyList<Verknuepfung> Verknuepfungen, IReadOnlyList<Klaerfall> Klaerfaelle);
