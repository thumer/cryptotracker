using System.Text.Json;

namespace CryptoTracker.Application.Assistent;

/// <summary>Ein Eintrag des Gesprächs, wie ihn das Sprachmodell bekommt.</summary>
public abstract record Modelleintrag;

public sealed record Modelltext(bool VonPerson, string Text) : Modelleintrag;

/// <param name="Medientyp">Zum Beispiel <c>image/png</c>.</param>
public sealed record Modellbild(string Medientyp, byte[] Inhalt);

/// <summary>Eine Nachricht der Person mit Bildern.</summary>
public sealed record Modellbilder(string Text, IReadOnlyList<Modellbild> Bilder) : Modelleintrag;

/// <summary>Was das Modell in dieser Antwort selbst geschickt hat; es geht mit den Ergebnissen unverändert zurück.</summary>
public sealed record Modellrohdaten(string Json) : Modelleintrag;

public sealed record Werkzeugergebnis(string AufrufId, string Ergebnis) : Modelleintrag;

public sealed record Werkzeugaufruf(string AufrufId, string Name, string Argumente);

/// <param name="Schema">JSON-Schema der Angaben.</param>
public sealed record Werkzeugangebot(string Name, string Beschreibung, string Schema);

/// <param name="Gecacht">Teil der Eingabe, der günstiger verrechnet wird.</param>
public sealed record Tokens(long Eingabe, long Gecacht, long Ausgabe)
{
    public static readonly Tokens Keine = new(0, 0, 0);
    public static Tokens operator +(Tokens a, Tokens b) => new(a.Eingabe + b.Eingabe, a.Gecacht + b.Gecacht, a.Ausgabe + b.Ausgabe);
}

public enum Modellproblem { NichtErreichbar, Ausgelastet, Abgelehnt, Gefiltert, ZuLang }

/// <param name="Problem">Gesetzt, wenn es keine Antwort gibt.</param>
public sealed record Modellantwort(string? Text, IReadOnlyList<Werkzeugaufruf> Aufrufe, IReadOnlyList<Modelleintrag> Ausgabe, Tokens Tokens, Modellproblem? Problem = null)
{
    public static Modellantwort Gescheitert(Modellproblem problem, Tokens? tokens = null) => new(null, [], [], tokens ?? Tokens.Keine, problem);
}

/// <summary>Das Sprachmodell. Jede Anfrage steht für sich; beim Anbieter wird kein Gespräch geführt.</summary>
public interface IAssistentmodell
{
    bool Eingerichtet { get; }

    /// <summary>Wie das Modell heißt, für die Anzeige.</summary>
    string Name { get; }

    Task<Modellantwort> AntworteAsync(string anweisungen, IReadOnlyList<Modelleintrag> verlauf, IReadOnlyList<Werkzeugangebot> werkzeuge, CancellationToken abbruch);
}

/// <summary>Angaben eines Aufrufs. Das Modell schreibt sie; was nicht passt, gilt als nicht angegeben.</summary>
public sealed class Angaben(JsonElement json)
{
    private JsonElement? Feld(string name) => json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var wert) ? wert : null;

    public string? Text(string name) => Feld(name) is { ValueKind: JsonValueKind.String } w && w.GetString()?.Trim() is { Length: > 0 } text ? text : null;
    public int? Zahl(string name) => Feld(name) is { ValueKind: JsonValueKind.Number } w && w.TryGetInt32(out var zahl) ? zahl : null;
    public decimal? Dezimal(string name) => Feld(name) is { ValueKind: JsonValueKind.Number } w && w.TryGetDecimal(out var zahl) ? zahl : null;
    public bool Ja(string name) => Feld(name) is { ValueKind: JsonValueKind.True };
    public DateOnly? Tag(string name) => DateOnly.TryParseExact(Text(name), "yyyy-MM-dd", out var tag) ? tag : null;
}
