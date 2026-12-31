using System.Net.Http.Headers;
using System.Text.Json;
using CryptoTracker.Application;

namespace CryptoTracker.Infrastructure;

/// <summary>
/// Ergänzt die Kurse der Börse um Coins, die dort nicht gehandelt werden. Sie kommen von CoinGecko. Gefragt wird immer
/// nach der ganzen Liste; ob davon etwas im Bestand ist, bleibt hier.
/// </summary>
public sealed class ErgaenzteKurse(IKursquelle boerse, HttpClient http, TimeProvider uhr) : IKursquelle, IDisposable
{
    /// <summary>Kürzel aus den Listen und der Name bei CoinGecko. WDUCX hat dort nur einen Kurs von 2022 und zählt wie DUCX.</summary>
    private static readonly IReadOnlyDictionary<string, string> Namen = new Dictionary<string, string>
    {
        ["BabyDo"] = "baby-doge-coin", ["BABYDOGE"] = "baby-doge-coin", ["DUCX"] = "ducatus", ["WDUCX"] = "ducatus"
    };

    private static readonly string Adresse =
        $"https://api.coingecko.com/api/v3/simple/price?ids={string.Join(',', Namen.Values.Distinct())}&vs_currencies=eur&include_last_updated_at=true&precision=full";
    private static readonly TimeSpan Gueltig = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan NachFehler = TimeSpan.FromMinutes(1);
    /// <summary>Wird ein Coin nicht mehr gehandelt, bleibt dort sein letzter Kurs stehen. So einer zählt nicht.</summary>
    private static readonly TimeSpan Veraltet = TimeSpan.FromDays(3);

    private readonly SemaphoreSlim _sperre = new(1, 1);
    private IReadOnlyDictionary<string, (decimal Kurs, DateTimeOffset Zeit)> _weitere = new Dictionary<string, (decimal, DateTimeOffset)>();
    private DateTimeOffset _naechsterAbruf = DateTimeOffset.MinValue;

    public async Task<Kursliste> LadeAsync(CancellationToken abbruch)
    {
        var weitere = LadeWeitereAsync(abbruch);
        var kurse = await boerse.LadeAsync(abbruch);
        var dazu = await weitere;
        if (kurse.Stand is null)
            return kurse;
        var euro = new Dictionary<string, decimal>(kurse.Euro);
        foreach (var (symbol, name) in Namen)
            if (dazu.TryGetValue(name, out var k) && uhr.GetUtcNow() - k.Zeit < Veraltet)
                euro.TryAdd(symbol, k.Kurs);
        return kurse with { Euro = euro };
    }

    /// <summary>Höchstens alle zehn Minuten neu. Eine Störung hier darf die Kurse der Börse nicht aufhalten.</summary>
    private async Task<IReadOnlyDictionary<string, (decimal Kurs, DateTimeOffset Zeit)>> LadeWeitereAsync(CancellationToken abbruch)
    {
        await _sperre.WaitAsync(abbruch);
        try
        {
            if (uhr.GetUtcNow() < _naechsterAbruf)
                return _weitere;
            try
            {
                using var frist = CancellationTokenSource.CreateLinkedTokenSource(abbruch);
                frist.CancelAfter(TimeSpan.FromSeconds(5));
                using var anfrage = new HttpRequestMessage(HttpMethod.Get, Adresse);
                // Ohne Kennung lehnt CoinGecko Anfragen ab.
                anfrage.Headers.UserAgent.Add(new ProductInfoHeaderValue("dotnet-httpclient", "1.0"));
                using var antwort = await http.SendAsync(anfrage, frist.Token);
                antwort.EnsureSuccessStatusCode();
                using var dokument = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync(frist.Token));
                _weitere = Lies(dokument.RootElement);
                _naechsterAbruf = uhr.GetUtcNow() + Gueltig;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or FormatException
                || (e is OperationCanceledException && !abbruch.IsCancellationRequested))
            {
                _naechsterAbruf = uhr.GetUtcNow() + NachFehler;
            }

            return _weitere;
        }
        finally
        {
            _sperre.Release();
        }
    }

    private static Dictionary<string, (decimal, DateTimeOffset)> Lies(JsonElement antwort)
    {
        var kurse = new Dictionary<string, (decimal, DateTimeOffset)>();
        foreach (var coin in antwort.EnumerateObject())
            if (coin.Value.TryGetProperty("eur", out var kurs) && kurs.ValueKind == JsonValueKind.Number && kurs.GetDecimal() is > 0m and var k
                && coin.Value.TryGetProperty("last_updated_at", out var zeit) && zeit.ValueKind == JsonValueKind.Number)
                kurse[coin.Name] = (k, DateTimeOffset.FromUnixTimeSeconds(zeit.GetInt64()));
        return kurse;
    }

    public void Dispose() => _sperre.Dispose();
}
