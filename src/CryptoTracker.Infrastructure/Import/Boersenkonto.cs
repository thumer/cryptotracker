using System.Globalization;
using System.Net;
using System.Text.Json;
using CryptoTracker.Application.Import;

namespace CryptoTracker.Infrastructure.Import;

/// <param name="Kontostand">Was die Börse selbst als Bestand nennt.</param>
/// <param name="Original">Die unveränderten Antworten, zum Aufheben.</param>
public sealed record Kontoabruf(IReadOnlyList<Fund> Funde, IReadOnlyDictionary<string, decimal> Kontostand, byte[] Original)
{
    /// <summary>Ab wann die Börse wirklich etwas herausgegeben hat; <c>null</c>, wenn es der gewünschte Tag war.</summary>
    public DateTimeOffset? Ab { get; init; }
    /// <summary>Die Bewegungen von heute nennt die Börse erst morgen.</summary>
    public bool OhneHeute { get; init; }
    /// <summary>Was die Person zu diesem Abruf wissen muss.</summary>
    public IReadOnlyList<string> Hinweise { get; init; } = [];
}

/// <param name="Schritt">Was gerade geholt wird.</param>
public sealed record Abrufstand(string Schritt, int Fertig, int Gesamt);

/// <summary>Die Börse hat abgelehnt oder ist nicht erreichbar; der Text sagt, was zu tun ist.</summary>
/// <param name="code">Die Fehlernummer der Börse, falls es eine gibt.</param>
public sealed class Boersenfehler(string text, int code = 0) : Exception(text)
{
    public int Code => code;
}

/// <summary>Ein Konto bei einer Börse, nur zum Lesen.</summary>
public interface IBoersenkonto
{
    /// <summary>Prüft, ob der Schlüssel gilt und wirklich nur lesen darf.</summary>
    Task PruefeRechteAsync(CancellationToken abbruch);

    /// <param name="ab">Ältere Bewegungen werden nicht geholt.</param>
    /// <param name="coins">Coins, die in diesem Konto schon vorkamen.</param>
    Task<Kontoabruf> LiesAsync(DateTimeOffset ab, IEnumerable<string> coins, IProgress<Abrufstand> stand, CancellationToken abbruch);
}

public static class Boersenkonten
{
    public static IBoersenkonto Oeffne(Boerse boerse, HttpClient http, string schluessel, string geheimnis, TimeProvider uhr) => boerse switch
    {
        Boerse.Binance => new Binancekonto(http, schluessel, geheimnis, uhr),
        Boerse.BitcoinDe => new BitcoinDeKonto(http, schluessel, geheimnis, uhr),
        Boerse.Bitpanda => new Bitpandakonto(http, geheimnis, uhr),
        _ => throw new ArgumentOutOfRangeException(nameof(boerse))
    };
}

/// <summary>Stellt Abfragen (nur GET), wartet bei zu vielen und hebt die Antworten auf.</summary>
public abstract class Boersenabfrage(HttpClient http, TimeProvider uhr, Boerse boerse)
{
    private const int MeisteVersuche = 5;
    private static readonly TimeSpan LaengstesWarten = TimeSpan.FromMinutes(2);
    private readonly Dictionary<string, List<JsonElement>> _original = [];

    protected TimeProvider Uhr => uhr;

    protected abstract void Unterschreibe(HttpRequestMessage anfrage);

    /// <param name="inhalt"><c>null</c>, wenn die Antwort kein JSON war, etwa eine Sperrseite.</param>
    protected abstract Boersenfehler Fehler(HttpStatusCode status, JsonElement? inhalt);

    /// <summary>Wie lange gewartet wird, bevor dieselbe Abfrage noch einmal gestellt wird; <c>null</c> heißt gar nicht.</summary>
    protected virtual TimeSpan? Pause(HttpStatusCode status, JsonElement? inhalt, int versuch) => status == HttpStatusCode.TooManyRequests ? TimeSpan.FromSeconds(30) : null;

    /// <param name="aufheben">Unter welchem Namen die Antwort aufgehoben wird; <c>null</c> heißt gar nicht.</param>
    protected async Task<JsonElement> Hole(string adresse, string? aufheben, CancellationToken abbruch)
    {
        for (var versuch = 1; ; versuch++)
        {
            using var anfrage = new HttpRequestMessage(HttpMethod.Get, adresse);
            Unterschreibe(anfrage);
            HttpResponseMessage antwort;
            try
            {
                antwort = await http.SendAsync(anfrage, abbruch);
            }
            catch (HttpRequestException)
            {
                throw new Boersenfehler($"{boerse.Name()} ist nicht erreichbar. Bitte später noch einmal versuchen.");
            }
            using (antwort)
            {
                var inhalt = Lies(await antwort.Content.ReadAsStringAsync(abbruch));
                if (antwort.IsSuccessStatusCode && inhalt is { } gelesen)
                {
                    if (aufheben is not null)
                        HebeAuf(aufheben, gelesen);
                    return gelesen;
                }
                if (versuch < MeisteVersuche && Pause(antwort.StatusCode, inhalt, versuch) is { } pause)
                {
                    pause = antwort.Headers.RetryAfter?.Delta ?? pause;
                    if (pause <= LaengstesWarten)
                    {
                        await Task.Delay(pause, uhr, abbruch);
                        continue;
                    }
                }
                throw Fehler(antwort.StatusCode, inhalt);
            }
        }
    }

    protected void HebeAuf(string name, JsonElement inhalt) => (_original.TryGetValue(name, out var liste) ? liste : _original[name] = []).Add(inhalt);

    protected byte[] Original() => JsonSerializer.SerializeToUtf8Bytes(_original);

    protected Boersenfehler Unbekannt(HttpStatusCode status, string code) => new((int)status is 429 or 403
        ? $"{boerse.Name()} lässt im Moment keine weiteren Abfragen zu. Bitte in ein paar Minuten noch einmal versuchen."
        : $"{boerse.Name()} hat die Abfrage nicht beantwortet (Status {(int)status}{(code == "" ? "" : $", {code}")}). Bitte später noch einmal versuchen.");

    /// <summary>Fehlt eine Liste, ist die Antwort anders als gedacht. Das darf nicht aussehen wie „keine Bewegungen“.</summary>
    protected static List<JsonElement> Liste(JsonElement e, string name)
        => e.TryGetProperty(name, out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().ToList() : throw new FormatException(name);

    protected static JsonElement? Teil(JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var w) && w.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) ? w : null;

    protected static string Text(JsonElement e, string name) => Teil(e, name) is { } w ? w.ValueKind == JsonValueKind.String ? w.GetString()! : w.GetRawText() : "";

    /// <summary>Beträge kommen als Zahl oder Text, bei bitcoin.de auch mit Beistrich („418,31“).</summary>
    protected static decimal Zahl(JsonElement e, string name)
    {
        var text = Text(e, name);
        if (text.LastIndexOf(',') > text.LastIndexOf('.'))
            text = text.Replace(".", "").Replace(',', '.');
        return decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    protected static DateTimeOffset Zeit(JsonElement e, string name) => DateTimeOffset.Parse(Text(e, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUniversalTime();

    private static JsonElement? Lies(string text)
    {
        try
        {
            using var dokument = JsonDocument.Parse(text);
            return dokument.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
