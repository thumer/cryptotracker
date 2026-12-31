using System.Net;
using CryptoTracker.Application;
using CryptoTracker.Infrastructure;
using FluentAssertions;

namespace CryptoTracker.Tests.Application;

/// <summary>Antwortet anstelle von CoinGecko; alle Kurse sind erfunden.</summary>
public class ErgaenzteKurseTests
{
    private static readonly DateTimeOffset Jetzt = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private sealed class Boerse(Kursliste kurse) : IKursquelle
    {
        public Task<Kursliste> LadeAsync(CancellationToken abbruch) => Task.FromResult(kurse);
    }

    private sealed class Uhr : TimeProvider
    {
        public DateTimeOffset Zeit { get; set; } = Jetzt;
        public override DateTimeOffset GetUtcNow() => Zeit;
    }

    private sealed class Gegenstelle(Func<string?> inhalt) : HttpMessageHandler
    {
        public List<string> Anfragen { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken abbruch)
        {
            Anfragen.Add(anfrage.RequestUri!.Query);
            return Task.FromResult(inhalt() is { } text
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) }
                : new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        }
    }

    private static readonly Kursliste VonDerBoerse = new(Jetzt, new Dictionary<string, decimal> { ["BTC"] = 50000m });

    private static string Antwort(DateTimeOffset stand) => $$"""
        { "baby-doge-coin": { "eur": 2.5e-10, "last_updated_at": {{Jetzt.ToUnixTimeSeconds()}} }, "ducatus": { "eur": 0.004, "last_updated_at": {{stand.ToUnixTimeSeconds()}} } }
        """;

    [Fact]
    public async Task ErgaenztWasDieBoerseNichtKennt()
    {
        var kurse = await new ErgaenzteKurse(new Boerse(VonDerBoerse), new HttpClient(new Gegenstelle(() => Antwort(Jetzt))), new Uhr()).LadeAsync(default);

        kurse.Stand.Should().Be(Jetzt);
        (kurse.Fuer("BTC"), kurse.Fuer("BabyDo"), kurse.Fuer("WDUCX")).Should().Be((50000m, 0.00000000025m, 0.004m));
    }

    [Fact]
    public async Task DerKursDerBoerseGehtVor()
    {
        var boerse = new Boerse(new Kursliste(Jetzt, new Dictionary<string, decimal> { ["DUCX"] = 1m }));

        (await new ErgaenzteKurse(boerse, new HttpClient(new Gegenstelle(() => Antwort(Jetzt))), new Uhr()).LadeAsync(default)).Fuer("DUCX").Should().Be(1m);
    }

    [Fact]
    public async Task EinStehengebliebenerKursZaehltNicht()
    {
        var kurse = await new ErgaenzteKurse(new Boerse(VonDerBoerse), new HttpClient(new Gegenstelle(() => Antwort(Jetzt.AddDays(-30)))), new Uhr()).LadeAsync(default);

        kurse.Fuer("WDUCX").Should().BeNull();
        kurse.Fuer("BabyDo").Should().NotBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("kein json")]
    [InlineData("[]")]
    [InlineData("""{ "ducatus": { "eur": null } }""")]
    public async Task EineStoerungLaesstDieKurseDerBoerseStehen(string? inhalt)
    {
        var kurse = await new ErgaenzteKurse(new Boerse(VonDerBoerse), new HttpClient(new Gegenstelle(() => inhalt)), new Uhr()).LadeAsync(default);

        kurse.Euro.Should().BeEquivalentTo(VonDerBoerse.Euro);
    }

    [Fact]
    public async Task FragtHoechstensAlleZehnMinutenUndBehaeltDenLetztenKurs()
    {
        var (uhr, erreichbar) = (new Uhr(), true);
        var g = new Gegenstelle(() => erreichbar ? Antwort(Jetzt) : null);
        var quelle = new ErgaenzteKurse(new Boerse(VonDerBoerse), new HttpClient(g), uhr);

        await quelle.LadeAsync(default);
        await quelle.LadeAsync(default);
        g.Anfragen.Should().ContainSingle();

        (uhr.Zeit, erreichbar) = (Jetzt.AddMinutes(11), false);
        (await quelle.LadeAsync(default)).Fuer("WDUCX").Should().Be(0.004m);
        g.Anfragen.Should().HaveCount(2);
    }
}
