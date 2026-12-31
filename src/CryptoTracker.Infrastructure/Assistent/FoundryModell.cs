using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Azure.Core;
using Azure.Identity;
using CryptoTracker.Application.Assistent;
using Microsoft.Extensions.Logging;

namespace CryptoTracker.Infrastructure.Assistent;

public sealed class FoundryOptions
{
    public const string SectionName = "Assistent";

    public string Endpoint { get; set; } = "";
    public string Deployment { get; set; } = "";
    public string Aufwand { get; set; } = "medium";
    /// <summary>Samt dem, was das Modell vor der Antwort überlegt.</summary>
    public int MaxAusgabeTokens { get; set; } = 16_000;
}

/// <summary>
/// Das Sprachmodell in Azure (Foundry) über die Responses API, angemeldet mit der Identität der Anwendung; einen Schlüssel gibt es nicht.
/// Jede Anfrage steht für sich (<c>store: false</c>). Die Überlegungen des Modells kommen verschlüsselt zurück und gehen mit den
/// Ergebnissen der Werkzeuge unverändert wieder mit.
/// </summary>
/// <remarks>Ins Protokoll kommen nur Status, Fehlercode, Dauer und Tokens, nie eine Frage, eine Antwort oder ein Ergebnis.</remarks>
public sealed partial class FoundryModell(HttpClient http, TokenCredential anmeldung, FoundryOptions optionen, ILogger<FoundryModell> protokoll) : IAssistentmodell
{
    private static readonly TokenRequestContext Bereich = new(["https://cognitiveservices.azure.com/.default"]);
    private readonly Uri? _adresse = optionen.Endpoint is { Length: > 0 } e ? new Uri(new Uri(e.EndsWith('/') ? e : e + "/"), "openai/v1/responses") : null;

    public bool Eingerichtet => _adresse is not null && optionen.Deployment != "";
    public string Name => optionen.Deployment;

    public async Task<Modellantwort> AntworteAsync(string anweisungen, IReadOnlyList<Modelleintrag> verlauf, IReadOnlyList<Werkzeugangebot> werkzeuge, CancellationToken abbruch)
    {
        var anfrage = new JsonObject
        {
            ["model"] = optionen.Deployment,
            ["instructions"] = anweisungen,
            ["input"] = Eingabe(verlauf),
            ["store"] = false,
            ["include"] = new JsonArray("reasoning.encrypted_content"),
            ["max_output_tokens"] = optionen.MaxAusgabeTokens,
            ["reasoning"] = new JsonObject { ["effort"] = optionen.Aufwand }
        };
        if (werkzeuge.Count > 0)
            anfrage["tools"] = new JsonArray([.. werkzeuge.Select(w => new JsonObject
            {
                ["type"] = "function", ["name"] = w.Name, ["description"] = w.Beschreibung, ["parameters"] = JsonNode.Parse(w.Schema),
                // Freiwillige Angaben bleiben freiwillig; geprüft werden alle in den Werkzeugen.
                ["strict"] = false
            })]);

        var uhr = Stopwatch.StartNew();
        try
        {
            using var antwort = await SendeAsync(anfrage.ToJsonString(), abbruch);
            using var json = await JsonDocument.ParseAsync(await antwort.Content.ReadAsStreamAsync(abbruch), cancellationToken: abbruch);
            if (!antwort.IsSuccessStatusCode)
            {
                var code = Fehlercode(json.RootElement);
                Abgelehnt(protokoll, (int)antwort.StatusCode, code, uhr.ElapsedMilliseconds);
                return Modellantwort.Gescheitert(Problem(antwort.StatusCode, code));
            }
            var ergebnis = Lies(json.RootElement);
            Beantwortet(protokoll, ergebnis.Problem?.ToString() ?? "ok", ergebnis.Tokens.Eingabe, ergebnis.Tokens.Gecacht, ergebnis.Tokens.Ausgabe, uhr.ElapsedMilliseconds);
            return ergebnis;
        }
        catch (AuthenticationFailedException)
        {
            Gescheitert(protokoll, nameof(AuthenticationFailedException), uhr.ElapsedMilliseconds);
            return Modellantwort.Gescheitert(Modellproblem.Abgelehnt);
        }
        catch (Exception fehler) when (fehler is HttpRequestException or JsonException)
        {
            Gescheitert(protokoll, fehler.GetType().Name, uhr.ElapsedMilliseconds);
            return Modellantwort.Gescheitert(Modellproblem.NichtErreichbar);
        }
    }

    private async Task<HttpResponseMessage> SendeAsync(string anfrage, CancellationToken abbruch)
    {
        for (var versuch = 1; ; versuch++)
        {
            using var nachricht = new HttpRequestMessage(HttpMethod.Post, _adresse) { Content = new StringContent(anfrage, Encoding.UTF8, "application/json") };
            nachricht.Headers.Authorization = new AuthenticationHeaderValue("Bearer", (await anmeldung.GetTokenAsync(Bereich, abbruch)).Token);
            var antwort = await http.SendAsync(nachricht, abbruch);
            // Nicht angenommen heißt nicht gerechnet und nicht verrechnet; ein zweiter Versuch kostet nichts.
            if (versuch > 1 || antwort.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable))
                return antwort;
            var warten = antwort.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
            if (warten > TimeSpan.FromSeconds(20))
                return antwort;
            antwort.Dispose();
            await Task.Delay(warten, abbruch);
        }
    }

    internal static JsonArray Eingabe(IReadOnlyList<Modelleintrag> verlauf) => new([.. verlauf.Select(e => e switch
    {
        Modelltext t => new JsonObject { ["type"] = "message", ["role"] = t.VonPerson ? "user" : "assistant", ["content"] = t.Text },
        Modellbilder b => new JsonObject
        {
            ["type"] = "message", ["role"] = "user",
            ["content"] = new JsonArray(
            [
                new JsonObject { ["type"] = "input_text", ["text"] = b.Text },
                // „high“, weil es auf jede Nachkommastelle ankommt.
                .. b.Bilder.Select(i => new JsonObject { ["type"] = "input_image", ["image_url"] = $"data:{i.Medientyp};base64,{Convert.ToBase64String(i.Inhalt)}", ["detail"] = "high" })
            ])
        },
        Werkzeugergebnis w => new JsonObject { ["type"] = "function_call_output", ["call_id"] = w.AufrufId, ["output"] = w.Ergebnis },
        Modellrohdaten r => JsonNode.Parse(r.Json),
        _ => throw new InvalidOperationException($"Unbekannter Eintrag {e.GetType().Name}.")
    })]);

    internal static Modellantwort Lies(JsonElement antwort)
    {
        var tokens = Verbrauch(antwort);
        switch (Text(antwort, "status"))
        {
            case "failed" or "cancelled":
                return Modellantwort.Gescheitert(Modellproblem.NichtErreichbar, tokens);
            case "incomplete":
                var grund = antwort.TryGetProperty("incomplete_details", out var d) ? Text(d, "reason") : null;
                return Modellantwort.Gescheitert(grund == "content_filter" ? Modellproblem.Gefiltert : Modellproblem.ZuLang, tokens);
        }

        var (aufrufe, ausgabe, text) = (new List<Werkzeugaufruf>(), new List<Modelleintrag>(), new StringBuilder());
        foreach (var teil in Liste(antwort, "output"))
        {
            ausgabe.Add(new Modellrohdaten(teil.GetRawText()));
            if (Text(teil, "type") == "function_call" && Text(teil, "call_id") is { } id && Text(teil, "name") is { } name)
                aufrufe.Add(new Werkzeugaufruf(id, name, Text(teil, "arguments") ?? ""));
            else if (Text(teil, "type") == "message")
                foreach (var stueck in Liste(teil, "content"))
                    text.Append(Text(stueck, "text") ?? Text(stueck, "refusal"));
        }
        return new Modellantwort(text.Length > 0 ? text.ToString() : null, aufrufe, ausgabe, tokens);
    }

    private static Tokens Verbrauch(JsonElement antwort)
    {
        if (!antwort.TryGetProperty("usage", out var u) || u.ValueKind != JsonValueKind.Object)
            return Tokens.Keine;
        var eingabe = Zahl(u, "input_tokens");
        return new Tokens(eingabe, u.TryGetProperty("input_tokens_details", out var d) ? Math.Min(eingabe, Zahl(d, "cached_tokens")) : 0, Zahl(u, "output_tokens"));
    }

    private static Modellproblem Problem(HttpStatusCode status, string code)
        => code.Contains("content_filter", StringComparison.OrdinalIgnoreCase) ? Modellproblem.Gefiltert
            : status == HttpStatusCode.TooManyRequests ? Modellproblem.Ausgelastet
            : (int)status >= 500 || status == HttpStatusCode.RequestTimeout ? Modellproblem.NichtErreichbar
            : Modellproblem.Abgelehnt;

    /// <summary>Nur der Code; die Meldung könnte die Anfrage wiederholen.</summary>
    private static string Fehlercode(JsonElement json) => json.ValueKind == JsonValueKind.Object && json.TryGetProperty("error", out var f) && Text(f, "code") is { } code ? code : "-";

    private static string? Text(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null;
    private static long Zahl(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var w) && w.TryGetInt64(out var z) && z > 0 ? z : 0;
    private static IEnumerable<JsonElement> Liste(JsonElement e, string name) => e.TryGetProperty(name, out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray() : [];

    [LoggerMessage(Level = LogLevel.Information, Message = "Assistant model answered ({Outcome}), tokens in {Input} (cached {Cached}) out {Output}, {ElapsedMs} ms.")]
    private static partial void Beantwortet(ILogger logger, string outcome, long input, long cached, long output, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Assistant model refused with status {Status}, code {Code}, {ElapsedMs} ms.")]
    private static partial void Abgelehnt(ILogger logger, int status, string code, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Assistant model not reachable ({Error}), {ElapsedMs} ms.")]
    private static partial void Gescheitert(ILogger logger, string error, long elapsedMs);
}
