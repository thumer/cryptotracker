namespace CryptoTracker.Application.Assistent;

/// <param name="Schritte">Was für eine Antwort nachgesehen wurde.</param>
public sealed record Nachricht(bool VonPerson, string Text, DateTimeOffset Zeit, IReadOnlyList<string> Schritte);

/// <summary>Ein Gespräch gehört der Person, die es begonnen hat; niemand sonst sieht es.</summary>
public sealed record Gespraech(string Id, Guid? Benutzer, string Titel, DateTimeOffset Zeit, IReadOnlyList<Nachricht> Nachrichten);

/// <summary>Gespräche und Verbrauch. Sie sind keine Steuerdaten: Sie lassen sich löschen und stehen in keiner Sicherung.</summary>
public sealed record Assistentbuch
{
    public static readonly Assistentbuch Leer = new();

    public IReadOnlyList<Gespraech> Gespraeche { get; init; } = [];
    /// <summary>Je Monat („2026-12“).</summary>
    public IReadOnlyDictionary<string, Tokens> Verbrauch { get; init; } = new Dictionary<string, Tokens>();

    public Assistentbuch Mit(Gespraech gespraech) => this with { Gespraeche = [gespraech, .. Gespraeche.Where(g => g.Id != gespraech.Id)] };

    public Assistentbuch Ohne(string id) => this with { Gespraeche = Gespraeche.Where(g => g.Id != id).ToList() };

    public Assistentbuch MitVerbrauch(string monat, Tokens tokens)
        => this with { Verbrauch = new Dictionary<string, Tokens>(Verbrauch) { [monat] = Verbrauch.GetValueOrDefault(monat, Tokens.Keine) + tokens } };
}

public interface IAssistentablage
{
    Assistentbuch Assistentbuch();
    void Aendere(Func<Assistentbuch, Assistentbuch> aenderung);
}

/// <summary>Preise in Euro je Million Tokens und das Monatslimit.</summary>
public sealed class Assistentkosten
{
    public decimal EingabeJeMillion { get; set; } = 2.1877m;
    public decimal GecachtJeMillion { get; set; } = 0.1094m;
    public decimal AusgabeJeMillion { get; set; } = 10.9384m;
    public decimal MonatslimitEuro { get; set; } = 10m;

    public decimal Euro(Tokens t)
        => Math.Round(((t.Eingabe - t.Gecacht) * EingabeJeMillion + t.Gecacht * GecachtJeMillion + t.Ausgabe * AusgabeJeMillion) / 1_000_000m, 2, MidpointRounding.AwayFromZero);
}
