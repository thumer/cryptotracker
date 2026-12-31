using System.Globalization;
using System.Text.Json;
using CryptoTracker.Application;
using CryptoTracker.Application.Import;
using System.Net;

namespace CryptoTracker.Infrastructure;

/// <summary>
/// Öffentliche Kurse der Börse. Die aktuellen kommen immer für alle Coins auf einmal; welche davon im Bestand sind, bleibt hier.
/// </summary>
public sealed class Binancekurse(HttpClient http, TimeProvider uhr) : IKursquelle, ITageskurse
{
    private const string Adresse = "https://data-api.binance.vision/api/v3/";
    /// <summary>Referenzkurse der Europäischen Zentralbank: wie viele Dollar ein Euro wert war.</summary>
    private const string Zentralbank = "https://data-api.ecb.europa.eu/service/data/EXR/D.USD.EUR.SP00.A";
    private static readonly TimeSpan Gueltig = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan NachFehler = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _sperre = new(1, 1);
    private Kursliste _kurse = Kursliste.Leer;
    private DateTimeOffset _naechsterAbruf = DateTimeOffset.MinValue;

    /// <summary>Höchstens alle zehn Minuten neu. Ohne Verbindung bleiben die letzten Kurse mit ihrem alten Stand.</summary>
    public async Task<Kursliste> LadeAsync(CancellationToken abbruch)
    {
        await _sperre.WaitAsync(abbruch);
        try
        {
            if (uhr.GetUtcNow() < _naechsterAbruf)
                return _kurse;
            try
            {
                using var frist = CancellationTokenSource.CreateLinkedTokenSource(abbruch);
                frist.CancelAfter(TimeSpan.FromSeconds(8));
                await using var strom = await http.GetStreamAsync($"{Adresse}ticker/price", frist.Token);
                using var dokument = await JsonDocument.ParseAsync(strom, cancellationToken: frist.Token);
                _kurse = new Kursliste(uhr.GetUtcNow(), InEuro(dokument.RootElement.EnumerateArray()
                    .ToDictionary(e => e.GetProperty("symbol").GetString()!, e => Zahl(e.GetProperty("price").GetString()!))));
                _naechsterAbruf = uhr.GetUtcNow() + Gueltig;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !abbruch.IsCancellationRequested))
            {
                _naechsterAbruf = uhr.GetUtcNow() + NachFehler;
            }

            return _kurse;
        }
        finally
        {
            _sperre.Release();
        }
    }

    /// <summary>Direkt gegen Euro, sonst über den Dollar.</summary>
    public static IReadOnlyDictionary<string, decimal> InEuro(IReadOnlyDictionary<string, decimal> paare)
    {
        var euro = new Dictionary<string, decimal>();
        if (paare.GetValueOrDefault("EURUSDT") is var dollar and > 0m)
        {
            foreach (var (paar, kurs) in paare)
                if (paar.EndsWith("USDT", StringComparison.Ordinal) && kurs > 0m)
                    euro[paar[..^4]] = kurs / dollar;
            euro["USDT"] = 1m / dollar;
            euro.Remove("EUR");
        }

        foreach (var (paar, kurs) in paare)
            if (paar.EndsWith("EUR", StringComparison.Ordinal) && kurs > 0m)
                euro[paar[..^3]] = kurs;
        return euro;
    }

    /// <summary>Schlusskurs eines Tages in Euro; <c>null</c>, wenn die Börse den Coin an diesem Tag nicht gehandelt hat.</summary>
    public async Task<decimal?> TageskursAsync(string symbol, DateOnly tag, CancellationToken abbruch = default)
    {
        var dollar = symbol is "USDT" or "USDC" or "BUSD" or "FDUSD";
        var kurs = dollar ? null : await Schluss(symbol + "EUR", tag, abbruch);
        if (kurs is not null)
            return kurs;
        // Gegen Euro handelt Binance erst seit Jänner 2020. Davor zählt der Dollarkurs der Zentralbank.
        return (dollar ? 1m : await Schluss(symbol + "USDT", tag, abbruch)) is { } inDollar
            ? inDollar / (await Schluss("EURUSDT", tag, abbruch) ?? await Referenzkurs(tag, abbruch))
            : null;
    }

    /// <summary>An Wochenenden und Feiertagen gilt der letzte Kurs davor.</summary>
    private async Task<decimal?> Referenzkurs(DateOnly tag, CancellationToken abbruch)
    {
        using var antwort = await http.GetAsync($"{Zentralbank}?startPeriod={tag.AddDays(-7):yyyy-MM-dd}&endPeriod={tag:yyyy-MM-dd}&detail=dataonly&format=csvdata", abbruch);
        antwort.EnsureSuccessStatusCode();
        // Kopfzeile, dann je Tag eine Zeile, der jüngste zuletzt; Datum und Kurs stehen am Ende.
        var letzte = (await antwort.Content.ReadAsStringAsync(abbruch)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1).LastOrDefault();
        return letzte is null ? null : Zahl(letzte.Split(',')[^1]);
    }

    private async Task<decimal?> Schluss(string paar, DateOnly tag, CancellationToken abbruch)
    {
        var start = new DateTimeOffset(tag.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).ToUnixTimeMilliseconds();
        using var antwort = await http.GetAsync($"{Adresse}klines?symbol={Uri.EscapeDataString(paar)}&interval=1d&startTime={start}&limit=1", abbruch);
        // So antwortet die Börse auf ein Paar, das es nicht gibt. Alles andere ist eine Störung und kein fehlender Kurs.
        if (antwort.StatusCode == HttpStatusCode.BadRequest)
            return null;
        antwort.EnsureSuccessStatusCode();
        using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync(abbruch));
        // Gibt es den Tag nicht, liefert die Börse den nächsten; der zählt nicht.
        return dokument.RootElement.GetArrayLength() == 0 || dokument.RootElement[0][0].GetInt64() != start
            ? null
            : Zahl(dokument.RootElement[0][4].GetString()!);
    }

    private static decimal Zahl(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
}
