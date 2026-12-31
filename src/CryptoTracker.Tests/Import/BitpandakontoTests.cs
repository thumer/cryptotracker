using System.Net;
using System.Text.Json;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain.Uebernahme;
using CryptoTracker.Infrastructure.Import;
using FluentAssertions;

namespace CryptoTracker.Tests.Import;

/// <summary>Es geht nichts hinaus: Die Antworten kommen aus dem Test. Alle Werte sind erfunden.</summary>
public class BitpandakontoTests
{
    private static readonly DateTimeOffset Ab = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class Still : IProgress<Abrufstand> { public void Report(Abrufstand value) { } }

    private sealed class Boerse(object[][] seiten, string[] rechte, object[] bestand) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Anfragen { get; } = [];
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken abbruch)
        {
            Anfragen.Add(anfrage);
            var seite = anfrage.RequestUri!.Query.Contains("cursor=") ? int.Parse(anfrage.RequestUri.Query.Split("cursor=")[1]) : 0;
            object inhalt = anfrage.RequestUri.AbsolutePath switch
            {
                "/v1/api-keys/current" => new { data = new { scopes = rechte } },
                "/v1/portfolio" => new { data = bestand },
                "/v1/currencies" => new { data = new[] { new { id = "eur", symbol = "EUR", name = "Euro" } } },
                "/v1/assets" => new { data = new[] { Wert("btc", "CRYPTO"), Wert("eth", "CRYPTO"), Wert("best", "CRYPTO"), Wert("vsn", "CRYPTO"), Wert("xau", "METAL"), Wert("bci", "INDEX") } },
                _ => new { data = seiten[seite], has_next_page = seite + 1 < seiten.Length, next_cursor = seite + 1 < seiten.Length ? $"{seite + 1}" : null }
            };
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(JsonSerializer.Serialize(inhalt)) });
        }

        private static object Wert(string id, string art) => new { id, symbol = id.ToUpperInvariant(), name = id, type = art, group = art == "CRYPTO" ? "CRYPTOCOIN" : art };
    }

    private static object Vorgang(string art, params object[] teile) => new { operation_id = Guid.NewGuid(), operation_type = art, transactions = teile };

    /// <param name="menge">Mit Vorzeichen.</param>
    private static object Teil(string wert, decimal menge, string? handel = null, decimal gebuehr = 0m, decimal? danach = null, string status = "BOOKED_BALANCE_CHANGED", string? berichtigt = null, int tag = 10)
        => new Dictionary<string, object?>
        {
            [wert == "eur" ? "currency_id" : "asset_id"] = wert, ["flow"] = menge < 0m ? "OUTGOING" : "INCOMING", ["status"] = status, ["credited_at"] = $"2026-03-{tag}T08:00:00Z", ["wallet_id"] = "k-" + wert,
            ["asset_amount"] = new { value = Text(Math.Abs(menge)) }, ["fee_amount"] = new Dictionary<string, object> { ["value"] = Text(gebuehr), [wert == "eur" ? "currency_id" : "asset_id"] = wert },
            ["asset_balance_after"] = new { value = Text(danach ?? -1m) }, ["trade"] = handel is null ? null : new { trade_id = handel }, ["compensates"] = berichtigt
        };

    private static string Text(decimal d) => d.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<IReadOnlyList<Fund>> Lies(params object[] vorgaenge) => (await Hole(new Boerse([vorgaenge], ["balance", "transaction", "trading"], []))).Funde;
    private static Task<Kontoabruf> Hole(Boerse boerse) => new Bitpandakonto(new HttpClient(boerse), "schluessel", TimeProvider.System).LiesAsync(Ab, [], new Still(), default);

    private static (string, decimal, string, decimal, string?, decimal) Kurz(Fund f) => (f.Handel!.VonSymbol, f.Handel.VonMenge, f.Handel.NachSymbol, f.Handel.NachMenge, f.Handel.FremdSymbol, f.Handel.FremdGebuehr);

    [Fact]
    public async Task KaufUndVerkauf()
    {
        var funde = await Lies(
            Vorgang("sell", Teil("btc", -0.01m, "2", tag: 12), Teil("eur", 700m, "2", tag: 12)),
            Vorgang("buy", Teil("eur", -500m, "1"), Teil("btc", 0.01m, "1")));

        funde.Select(Kurz).Should().Equal(("EUR", 500m, "BTC", 0.01m, null, 0m), ("BTC", 0.01m, "EUR", 700m, null, 0m));
        funde.Should().OnlyContain(f => f.Vorbehalt == null && f.Ausgelassen == null);
    }

    [Fact]
    public async Task GebuehrInBest_GehoertZumHandelMitDerselbenNummer()
        => (await Lies(Vorgang("trading_premium", Teil("best", 0m, "1", gebuehr: 8m) is Dictionary<string, object?> t ? new Dictionary<string, object?>(t) { ["flow"] = "OUTGOING" } : null!),
                Vorgang("buy", Teil("eur", -500m, "1"), Teil("btc", 0.01m, "1"))))
            .Should().ContainSingle().Which.Should().Match<Fund>(f => f.Handel!.FremdSymbol == "BEST" && f.Handel.FremdGebuehr == 8m);

    [Fact]
    public async Task GebuehrInVsnImSelbenVorgang_IstKeinTausch()
        => Kurz((await Lies(Vorgang("buy", Teil("eur", -500m, "1"), Teil("btc", 0.01m, "1"), Teil("vsn", -3m, "1")))).Should().ContainSingle().Subject)
            .Should().Be(("EUR", 500m, "BTC", 0.01m, "VSN", 3m));

    [Fact]
    public async Task GebuehrOhneIhrenHandel_VerschwindetNicht()
        => (await Lies(Vorgang("trading_premium", Teil("best", -2m, "fehlt")))).Should().ContainSingle().Which.Bewegung.Should().Match<Transaktionszeile>(b => !b.Eingang && b.Menge == 2m && b.Einstufung == Einstufung.Gebuehr);

    [Fact]
    public async Task TauschUeberEuro_IstEinTauschCoinGegenCoin()
        => Kurz((await Lies(Vorgang("swap", Teil("btc", -0.1m, "1"), Teil("eur", 7000m, "1"), Teil("eur", -7000m, "2"), Teil("eth", 2m, "2")))).Should().ContainSingle().Subject)
            .Should().Be(("BTC", 0.1m, "ETH", 2m, null, 0m));

    [Fact]
    public async Task Staking_VerschiebtNur_UndDieBelohnungKommtDazu()
    {
        var funde = await Lies(
            Vorgang("staking_reward", Teil("eth", 0.01m, tag: 20)),
            Vorgang("unstake", Teil("eth", 0.5m, tag: 15)),
            Vorgang("stake", Teil("eth", -1m), Teil("eth", 1m)));

        funde[0].Ausgelassen.Should().Contain("innerhalb");
        funde[1].Bewegung!.Einstufung.Should().BeNull("eigene Coins, die zurückkommen, sind keine Belohnung");
        funde[2].Bewegung!.Einstufung.Should().Be(Einstufung.OhneKosten);
    }

    [Theory]
    [InlineData(1.5, 0.99, 0.01)]
    [InlineData(1.49, 1, 0.01)]
    public async Task Auszahlung_ObDieGebuehrEnthaltenIst_ZeigtDerKontostand(double danach, double netto, double gebuehr)
    {
        var funde = await Lies(
            Vorgang("withdrawal", Teil("eth", -1m, gebuehr: 0.01m, danach: (decimal)danach, tag: 12)),
            Vorgang("deposit", Teil("eth", 2.5m, danach: 2.5m)));

        funde[1].Bewegung.Should().Match<Transaktionszeile>(b => b.Netto == (decimal)netto && b.Gebuehr == (decimal)gebuehr && b.TransactionId == null);
    }

    [Fact]
    public async Task GeldUndAnderes_WirdAusgelassen()
    {
        var funde = await Lies(Vorgang("buy", Teil("eur", -100m, "1"), Teil("xau", 1m, "1")), Vorgang("deposit", Teil("eur", 100m)));

        funde.Should().HaveCount(2).And.OnlyContain(f => f.Ausgelassen != null);
    }

    [Theory]
    [InlineData("CANCELLED", "Nicht ausgeführt.")]
    [InlineData("BOOKED_BALANCE_UNCHANGED", "Noch nicht gebucht.")]
    public async Task OhneAenderungAmBestand_WirdAusgelassen(string status, string grund)
        => (await Lies(Vorgang("withdrawal", Teil("btc", -1m, status: status)))).Should().ContainSingle().Which.Ausgelassen.Should().Be(grund);

    [Fact]
    public async Task Unklares_MussEinePersonAnsehen()
    {
        (await Lies(Vorgang("deposit", Teil("btc", 1m, status: "OTHER")))).Single().Vorbehalt.Should().Contain("nicht bestätigen");
        (await Lies(Vorgang("compensation", Teil("btc", 1m, berichtigt: "x")))).Single().Vorbehalt.Should().Contain("berichtigt");
        (await Lies(Vorgang("sonstiges", Teil("eur", -100m), Teil("btc", 1m), Teil("eth", 1m)))).Should().HaveCount(2).And.OnlyContain(f => f.Vorbehalt!.Contains("mehrere Werte"));
    }

    [Fact]
    public async Task IndexKauf_ErgibtJeCoinEinenKauf()
        => (await Lies(Vorgang("index_buy", Teil("eur", -60m, "1"), Teil("btc", 0.001m, "1"), Teil("eur", -40m, "2"), Teil("eth", 0.02m, "2")))).Select(Kurz)
            .Should().BeEquivalentTo([("EUR", 60m, "BTC", 0.001m, (string?)null, 0m), ("EUR", 40m, "ETH", 0.02m, null, 0m)]);

    [Fact]
    public async Task SeitenUndKontostand()
    {
        var boerse = new Boerse([[Vorgang("deposit", Teil("btc", 1m, tag: 12))], [Vorgang("deposit", Teil("eth", 1m))]], ["balance", "transaction", "trading"],
            [new { asset_id = "btc", balance = new { value = "1" } }, new { asset_id = "xau", balance = new { value = "5" } }, new { currency_id = "eur", balance = new { value = "9" } }]);

        var abruf = await Hole(boerse);

        abruf.Funde.Select(f => f.Bewegung!.Symbol).Should().Equal("ETH", "BTC");
        abruf.Kontostand.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["BTC"] = 1m });
        boerse.Anfragen.Should().OnlyContain(a => a.Method == HttpMethod.Get && a.RequestUri!.Host == "api.public.bitpanda.com" && a.Headers.GetValues("x-api-key").Single() == "schluessel");
    }

    [Theory]
    [InlineData("trading-write")]
    [InlineData("earn-write")]
    [InlineData("card-write")]
    [InlineData("neues-recht")]
    public async Task SchluesselMitMehrAlsLeserecht_WirdAbgelehnt(string recht)
        => await FluentActions.Awaiting(() => Hole(new Boerse([[]], ["balance", "transaction", "trading", recht], []))).Should().ThrowAsync<Boersenfehler>().WithMessage($"*mehr als lesen*{recht}*");

    [Fact]
    public async Task SchluesselOhneLeserecht_SagtWasFehlt()
        => await FluentActions.Awaiting(() => Hole(new Boerse([[]], ["trading"], []))).Should().ThrowAsync<Boersenfehler>().WithMessage("*fehlt*„balance“*");

    [Fact]
    public async Task AbgelaufenerSchluessel_KommtAlsVerstaendlicherSatz()
        => await FluentActions.Awaiting(() => Hole(new Boerse([[]], [], []) { Status = HttpStatusCode.Unauthorized })).Should().ThrowAsync<Boersenfehler>().WithMessage("*nicht abgelaufen*");
}
