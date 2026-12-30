using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain.Uebernahme;
using CryptoTracker.Infrastructure.Import;
using FluentAssertions;

namespace CryptoTracker.Tests.Import;

/// <summary>Es geht nichts hinaus: Die Antworten kommen von der erfundenen Börse oder aus dem Test.</summary>
public class BinancekontoTests
{
    private static readonly DateTimeOffset Jetzt = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Steht still; gewartet wird nicht wirklich, sondern nur gezählt.</summary>
    private sealed class Uhr : TimeProvider
    {
        public List<TimeSpan> Gewartet { get; } = [];
        public override DateTimeOffset GetUtcNow() => Jetzt;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Gewartet.Add(dueTime);
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    private sealed class Still : IProgress<Abrufstand> { public void Report(Abrufstand value) { } }

    /// <summary>Beantwortet einzelne Pfade selbst, den Rest wie eine Börse ohne Bewegungen.</summary>
    private sealed class Boerse(Dictionary<string, Func<System.Collections.Specialized.NameValueCollection, (HttpStatusCode, object)>> antworten) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Anfragen { get; } = [];
        public (string Name, int Wert)? Kopf { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken abbruch)
        {
            Anfragen.Add(anfrage);
            var pfad = anfrage.RequestUri!.AbsolutePath;
            var (status, inhalt) = antworten.TryGetValue(pfad, out var eigene) ? eigene(HttpUtility.ParseQueryString(anfrage.RequestUri.Query)) : (HttpStatusCode.OK, pfad switch
            {
                "/api/v3/time" => new { serverTime = Jetzt.AddSeconds(5).ToUnixTimeMilliseconds() },
                "/sapi/v1/account/apiRestrictions" => new { enableReading = true, enableWithdrawals = false },
                "/api/v3/exchangeInfo" => new { symbols = new[] { new { symbol = "ETHUSDC", baseAsset = "ETH", quoteAsset = "USDC" }, new { symbol = "XYZUSDC", baseAsset = "XYZ", quoteAsset = "USDC" } } },
                "/api/v3/account" => new { balances = new[] { new { asset = "LDETH", free = "1.5", locked = "0" }, new { asset = "ETH", free = "0.5", locked = "0.25" } } },
                "/sapi/v1/convert/tradeFlow" => new { list = Array.Empty<object>(), moreData = false },
                "/sapi/v1/fiat/payments" => new { data = Array.Empty<object>() },
                "/sapi/v1/asset/assetDividend" => new { rows = Array.Empty<object>() },
                "/sapi/v1/asset/dribblet" => new { userAssetDribblets = Array.Empty<object>() },
                _ => (object)Array.Empty<object>()
            });
            var antwort = new HttpResponseMessage(status) { Content = new StringContent(JsonSerializer.Serialize(inhalt)) };
            if (Kopf is { } k)
                antwort.Headers.Add(k.Name, k.Wert.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return Task.FromResult(antwort);
        }
    }

    private static async Task<(Kontoabruf Abruf, Boerse Boerse)> Lies(Dictionary<string, Func<System.Collections.Specialized.NameValueCollection, (HttpStatusCode, object)>> antworten, int tage = 60)
    {
        var boerse = new Boerse(antworten);
        return (await new Binancekonto(new HttpClient(boerse), "schluessel", "geheim", new Uhr()).LiesAsync(Jetzt.AddDays(-tage), ["ETH"], new Still(), default), boerse);
    }

    [Fact]
    public async Task Abruf_LiestAlleArtenVonBewegungen()
    {
        var abruf = await new Binancekonto(new HttpClient(new Beispielboerse()), "beispiel", "x", TimeProvider.System)
            .LiesAsync(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), [], new Still(), default);

        abruf.Funde.Where(f => f.Handel is not null).Select(f => f.Handel!).OrderBy(h => h.Zeit)
            .Select(h => (h.VonSymbol, h.VonMenge, h.VonGebuehr, h.NachSymbol, h.NachMenge, h.NachGebuehr)).Should().Equal(
                ("EUR", 196.40m, 3.60m, "SOL", 1.35m, 0m),
                ("ADA", 500m, 0m, "USDC", 310.5m, 0m),
                ("USDC", 560m, 0m, "SOL", 4m, 0.004m),
                ("SOL", 2m, 0m, "USDC", 281m, 0.281m));
        var bewegungen = abruf.Funde.Where(f => f.Bewegung is not null && f.Ausgelassen is null).Select(f => f.Bewegung!).ToList();
        bewegungen.Single(b => !b.Eingang).Should().BeEquivalentTo(new { Symbol = "SOL", Menge = 12.001m, Gebuehr = 0.001m, Zeit = new DateTimeOffset(2026, 5, 4, 18, 20, 11, TimeSpan.Zero) });
        bewegungen.Count(b => b.Einstufung == Einstufung.OhneKosten).Should().Be(6);
        abruf.Funde.Should().ContainSingle(f => f.Ausgelassen != null, "die abgebrochene Auszahlung zählt nicht");
        abruf.Kontostand.Should().Contain("USDC", 4391.219m);
    }

    [Fact]
    public async Task Abruf_FragtNurUndUnterschreibtMitDerUhrDerBoerse()
    {
        var (abruf, boerse) = await Lies([]);

        boerse.Anfragen.Should().OnlyContain(a => a.Method == HttpMethod.Get && a.RequestUri!.Host == "api.binance.com" && a.RequestUri.Scheme == "https");
        foreach (var a in boerse.Anfragen.Where(a => a.RequestUri!.Query.Contains("signature=")))
        {
            var teile = a.RequestUri!.Query[1..].Split("&signature=");
            teile[1].Should().Be(Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("geheim"), Encoding.UTF8.GetBytes(teile[0]))));
            teile[0].Should().Contain($"timestamp={Jetzt.AddSeconds(5).ToUnixTimeMilliseconds()}");
        }
        boerse.Anfragen.Where(a => a.RequestUri!.AbsolutePath == "/api/v3/myTrades").Should().ContainSingle("nach fremden Coins wird nicht gefragt");
        abruf.Kontostand.Should().Equal(new Dictionary<string, decimal> { ["ETH"] = 2.25m });
        Encoding.UTF8.GetString(abruf.Original).Should().NotContain("geheim").And.NotContain("schluessel");
    }

    [Theory]
    [InlineData("enableWithdrawals")]
    [InlineData("enableSpotAndMarginTrading")]
    [InlineData("permitsUniversalTransfer")]
    [InlineData("enableEtwasNeues")]
    public async Task Schluessel_DerMehrDarfAlsLesenWirdAbgelehnt(string recht)
    {
        var boerse = new Boerse(new() { ["/sapi/v1/account/apiRestrictions"] = _ => (HttpStatusCode.OK, new Dictionary<string, object> { ["enableReading"] = true, ["ipRestrict"] = true, [recht] = true }) });

        await FluentActions.Awaiting(() => new Binancekonto(new HttpClient(boerse), "s", "g", new Uhr()).LiesAsync(Jetzt, [], new Still(), default))
            .Should().ThrowAsync<Binancefehler>().WithMessage($"*mehr als lesen*{recht}*");
        boerse.Anfragen.Should().HaveCount(2, "nach der Uhrzeit und den Rechten ist Schluss");
    }

    [Fact]
    public async Task Handel_WirdSeiteFuerSeiteGeholt()
    {
        static object Kauf(long id) => new { id, qty = "1", quoteQty = "10", commission = "0", commissionAsset = "BNB", isBuyer = true, time = Jetzt.AddDays(-1).ToUnixTimeMilliseconds() };
        var (abruf, _) = await Lies(new()
        {
            ["/api/v3/myTrades"] = a => (HttpStatusCode.OK, Enumerable.Range(1, 1500).Where(i => i >= long.Parse(a["fromId"]!)).Take(1000).Select(i => Kauf(i)))
        });

        abruf.Funde.Should().HaveCount(1500);
    }

    [Fact]
    public async Task VolleListe_WirdInZweiHaelftenNocheinmalGeholt()
    {
        var zeiten = Enumerable.Range(0, 700).Select(i => Jetzt.AddDays(-50).AddHours(i).ToUnixTimeMilliseconds()).ToList();
        var (abruf, _) = await Lies(new()
        {
            ["/sapi/v1/asset/assetDividend"] = a => (HttpStatusCode.OK, new
            {
                rows = zeiten.Where(z => z >= long.Parse(a["startTime"]!) && z <= long.Parse(a["endTime"]!)).Take(500).Select(z => new { amount = "0.1", asset = "ETH", divTime = z, enInfo = "Staking" })
            })
        });

        abruf.Funde.Select(f => f.Zeit.ToUnixTimeMilliseconds()).Should().BeEquivalentTo(zeiten);
    }

    [Theory]
    [InlineData("X-MBX-USED-WEIGHT-1M", 5500)]
    [InlineData("X-SAPI-USED-UID-WEIGHT-1M", 170000)]
    public async Task KnappVorDerGrenze_WirdBisZurNaechstenMinuteGewartet(string kopf, int gewicht)
    {
        var uhr = new Uhr();
        var konto = new Binancekonto(new HttpClient(new Boerse([]) { Kopf = (kopf, gewicht) }), "s", "g", uhr);

        await konto.PruefeRechteAsync(default);

        uhr.Gewartet.Should().OnlyContain(t => t == TimeSpan.FromSeconds(61)).And.NotBeEmpty();
    }

    [Fact]
    public async Task ZuVieleAnfragen_WirdNachDerGenanntenPauseWiederholt()
    {
        var versuche = 0;
        var uhr = new Uhr();
        var boerse = new Boerse(new() { ["/sapi/v1/account/apiRestrictions"] = _ => ++versuche < 3 ? ((HttpStatusCode)429, new { code = -1003 }) : (HttpStatusCode.OK, new { enableReading = true }) });

        await new Binancekonto(new HttpClient(boerse), "s", "g", uhr).PruefeRechteAsync(default);

        versuche.Should().Be(3);
        uhr.Gewartet.Should().Equal(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, -2015, "*nimmt diesen Schlüssel nicht an*")]
    [InlineData(HttpStatusCode.BadRequest, -2008, "*nimmt diesen Schlüssel nicht an*")]
    [InlineData(HttpStatusCode.BadRequest, -1022, "*passt nicht zum API-Schlüssel*")]
    [InlineData((HttpStatusCode)418, -1003, "*in ein paar Minuten*")]
    [InlineData(HttpStatusCode.InternalServerError, 0, "*Status 500*")]
    public async Task Fehler_SagtWasZuTunIst(HttpStatusCode status, int code, string text)
        => await FluentActions.Awaiting(() => Lies(new() { ["/sapi/v1/account/apiRestrictions"] = _ => (status, new { code, msg = "x" }) })).Should().ThrowAsync<Binancefehler>().WithMessage(text);

    [Fact]
    public void Geheimnisschutz_OeffnetNurWasErSelbstGeschuetztHat()
    {
        var geschuetzt = Geheimnisschutz.Schuetze("streng geheim");

        geschuetzt.Should().NotContain("geheim");
        Geheimnisschutz.Oeffne(geschuetzt).Should().Be("streng geheim");
        Geheimnisschutz.Oeffne("AAAA").Should().BeNull();
    }
}
