using System.Net;
using CryptoTracker.Infrastructure;
using FluentAssertions;

namespace CryptoTracker.Tests.Import;

/// <summary>Antwortet anstelle von Binance und Zentralbank; alle Kurse sind erfunden.</summary>
public class TageskurseTests
{
    private const string Kopf = "KEY,FREQ,CURRENCY,CURRENCY_DENOM,EXR_TYPE,EXR_SUFFIX,TIME_PERIOD,OBS_VALUE\n";

    private sealed class Gegenstelle(Dictionary<string, decimal> paare, string zentralbank) : HttpMessageHandler
    {
        public List<string> Anfragen { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken abbruch)
        {
            var adresse = anfrage.RequestUri!;
            Anfragen.Add(adresse.Host);
            if (adresse.Host == "data-api.ecb.europa.eu")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(zentralbank) });
            var angaben = System.Web.HttpUtility.ParseQueryString(adresse.Query);
            var inhalt = paare.TryGetValue(angaben["symbol"]!, out var kurs) ? FormattableString.Invariant($"[[{angaben["startTime"]},\"1\",\"1\",\"1\",\"{kurs}\"]]") : "[]";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(inhalt) });
        }
    }

    private static Task<decimal?> Hole(Gegenstelle g, string coin) => new Binancekurse(new HttpClient(g), TimeProvider.System).TageskursAsync(coin, new DateOnly(2018, 1, 1));

    [Fact]
    public async Task OhneEurokursZaehltDerLetzteDollarkursDerZentralbank()
    {
        var g = new Gegenstelle(new() { ["ABCUSDT"] = 300m }, Kopf + "K,D,USD,EUR,SP00,A,2017-12-28,1.1\r\nK,D,USD,EUR,SP00,A,2017-12-29,1.2\r\n");
        (await Hole(g, "ABC")).Should().Be(250m);
    }

    [Fact]
    public async Task MitEurokursWirdDieZentralbankNichtGefragt()
    {
        var g = new Gegenstelle(new() { ["ABCUSDT"] = 300m, ["EURUSDT"] = 1.5m }, Kopf);
        (await Hole(g, "ABC")).Should().Be(200m);
        g.Anfragen.Should().NotContain("data-api.ecb.europa.eu");
    }

    [Fact]
    public async Task OhneKursDesCoinsGibtEsKeinen()
    {
        var g = new Gegenstelle([], Kopf + "K,D,USD,EUR,SP00,A,2017-12-29,1.2\n");
        (await Hole(g, "ABC")).Should().BeNull();
        g.Anfragen.Should().NotContain("data-api.ecb.europa.eu");
    }
}
