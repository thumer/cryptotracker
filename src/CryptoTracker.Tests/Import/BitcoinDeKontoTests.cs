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

/// <summary>Es geht nichts hinaus: Die Antworten kommen aus dem Test. Alle Werte sind erfunden.</summary>
public class BitcoinDeKontoTests
{
    private static readonly DateTimeOffset Jetzt = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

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

    private sealed class Boerse(Func<Uri, int, (int Status, string Inhalt)?> antworten) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Anfragen { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken abbruch)
        {
            Anfragen.Add(anfrage);
            var (status, inhalt) = antworten(anfrage.RequestUri!, Anfragen.Count) ?? anfrage.RequestUri!.AbsolutePath switch
            {
                "/v4/permissions" => (200, """{"permissions":["showAccountInfo","showAccountLedger","showPermissions"],"errors":[],"credits":20}"""),
                "/v4/account" => (200, """{"data":{"balances":{"btc":{"total_amount":"0.5"},"eth":{"total_amount":"0"},"eur":{"total_amount":"12,50"}},"encrypted_information":{"uid":"geheime-kennung"}},"errors":[],"credits":20}"""),
                _ => (200, Auszug())
            };
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(inhalt) });
        }
    }

    private static string Auszug(params string[] zeilen) => Seite(1, 1, zeilen);
    private static string Seite(int nr, int letzte, params string[] zeilen) => $$"""{"account_ledger":[{{string.Join(',', zeilen)}}],"page":{"current":{{nr}},"last":{{letzte}}},"errors":[],"credits":20}""";
    private static string Fehler(int code) => $$"""{"errors":[{"message":"x","code":{{code}}}],"credits":20}""";

    private static async Task<(Kontoabruf Abruf, Boerse Boerse, Uhr Uhr)> Lies(Func<Uri, int, (int, string)?> antworten, DateTimeOffset? ab = null, params string[] coins)
    {
        var (boerse, uhr) = (new Boerse(antworten), new Uhr());
        return (await new BitcoinDeKonto(new HttpClient(boerse), "schluessel", "geheim", uhr).LiesAsync(ab ?? Jetzt.AddDays(-300), coins, new Still(), default), boerse, uhr);
    }

    private static Func<Uri, int, (int, string)?> Nur(string coin, params string[] zeilen) => (u, _) => u.AbsolutePath == $"/v4/{coin}/account/ledger" ? (200, Auszug(zeilen)) : null;

    private const string Kauf = """{"date":"2026-08-10T12:12:41+02:00","type":"buy","reference":"AAA","trade":{"trade_id":"AAA","btc":{"before_fee":"0.10000000","after_fee":"0.09900000"},"euro":{"before_fee":"4.000,00","after_fee":"3960,00"}},"cashflow":"0.09900000"}""";
    private const string Verkauf = """{"date":"2026-08-13T10:20:27+02:00","type":"sell","reference":"BBB","trade":{"trade_id":"BBB","trading_pair":"btceur","currency_to_trade":{"currency":"btc","before_fee":"0.2","after_fee":"0.198"},"currency_to_pay":{"currency":"eur","before_fee":"9000.00","after_fee":"8910.00"}},"cashflow":"-0.2"}""";

    [Fact]
    public async Task KaufUndVerkauf_HabenDieselbeFormWieInDerDatei()
    {
        var (abruf, _, _) = await Lies(Nur("btc", Verkauf, Kauf));

        abruf.Funde.Select(f => f.Handel!).Select(h => (h.VonSymbol, h.VonMenge, h.VonGebuehr, h.NachSymbol, h.NachMenge, h.NachGebuehr)).Should().Equal(
            ("EUR", 3960m, 40m, "BTC", 0.099m, 0m),
            ("BTC", 0.2m, 0m, "EUR", 9000m, 90m));
        abruf.Funde[0].Zeit.Should().Be(new DateTimeOffset(2026, 8, 10, 10, 12, 41, TimeSpan.Zero));
        abruf.Funde.Should().OnlyContain(f => f.Vorbehalt == null);
    }

    [Fact]
    public async Task ZeileAusDerDatei_WirdWiedererkannt()
    {
        var datei = new Dateileser().Lies("btc.csv", Encoding.UTF8.GetBytes(
            "Datum;Typ;Währung;Referenz;Adresse;Kurs;\"Einheit (Kurs)\";\"Crypto vor Gebühr\";\"Menge vor Gebühr\";\"Einheit (Menge vor Gebühr)\";\"Crypto nach Bitcoin.de-Gebühr\";\"Menge nach Bitcoin.de-Gebühr\";\"Einheit (Menge nach Bitcoin.de-Gebühr)\";\"Zu- / Abgang\";Kontostand;Kommentar\n"
            + "\"2026-08-10 12:12:41\";Kauf;BTC;AAA;;40000.00;\"BTC / EUR\";0.10000000;4000.00;EUR;0.09900000;3960.00;EUR;0.09900000;0.09900000;\n"));
        var vorhanden = new Daten(datei.Funde.Where(f => f.Handel is not null).Select(f => f.Handel!).ToList(), []);

        Abgleich.Vergleiche((await Lies(Nur("btc", Kauf))).Abruf.Funde, vorhanden).Should().ContainSingle().Which.Zustand.Should().Be(Zeilenzustand.Vorhanden);
    }

    [Fact]
    public async Task TauschCoinGegenCoin_StehtInBeidenAuszuegenUndZaehltEinmal()
    {
        const string trade = """
            "trade":{"trade_id":"CCC","trading_pair":"ethbtc","primary_currency":{"currency_to_trade":{"currency":"eth","before_fee":"2.0","after_fee":"1.98"}},"secondary_currency":{"currency_to_pay":{"currency":"btc","before_fee":"0.10","after_fee":"0.099"}}}
            """;
        var (abruf, _, _) = await Lies((u, _) => u.AbsolutePath switch
        {
            "/v4/btc/account/ledger" => (200, Auszug($$"""{"date":"2026-08-14T11:00:00+02:00","type":"buy","reference":"CCC",{{trade}},"cashflow":"-0.10"}""")),
            "/v4/eth/account/ledger" => (200, Auszug($$"""{"date":"2026-08-14T11:00:00+02:00","type":"buy","reference":"CCC",{{trade}},"cashflow":"1.98"}""")),
            _ => null
        });

        var h = abruf.Funde.Should().ContainSingle().Which.Handel!;
        (h.VonSymbol, h.VonMenge + h.VonGebuehr, h.NachSymbol, h.NachMenge - h.NachGebuehr).Should().Be(("BTC", 0.10m, "ETH", 1.98m));
    }

    [Fact]
    public async Task Auszahlung_NimmtIhreNetzwerkgebuehrMit_UndGebuehrOhneAuszahlungBleibtSichtbar()
    {
        var (abruf, _, _) = await Lies(Nur("btc",
            """{"date":"2026-08-12T13:05:02+02:00","type":"payout","reference":"hash1","cashflow":"-0.05"}""",
            """{"date":"2026-08-12T13:05:02+02:00","type":"outgoing_fee_voluntary","reference":"hash1","cashflow":"-0.0002"}""",
            """{"date":"2026-08-20T13:05:02+02:00","type":"outgoing_fee_voluntary","reference":"hash2","cashflow":"-0.0003"}""",
            """{"date":"2026-08-21T13:05:02+02:00","type":"inpayment","reference":"hash3","cashflow":"0.01"}""",
            """{"date":"2026-08-22T13:05:02+02:00","type":"affiliate","reference":"","cashflow":"0.001"}"""));

        abruf.Funde.Select(f => f.Bewegung!).Select(b => (b.Eingang, b.Menge, b.Gebuehr, b.TransactionId, b.Einstufung)).Should().BeEquivalentTo(new (bool, decimal, decimal, string?, Einstufung?)[]
        {
            (false, 0.0502m, 0.0002m, "hash1", null), (false, 0.0003m, 0m, null, Einstufung.Gebuehr), (true, 0.01m, 0m, "hash3", null), (true, 0.001m, 0m, null, Einstufung.OhneKosten)
        });
    }

    [Fact]
    public async Task ZuAlterTag_NimmtDenNaechstenMoeglichenUndSagtEs()
    {
        var ab = new DateTimeOffset(2019, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var (abruf, boerse, _) = await Lies((u, _) => u.AbsolutePath.EndsWith("/ledger", StringComparison.Ordinal) && Beginn(u) < Jetzt.AddYears(-2).AddDays(-1) ? (422, Fehler(25)) : null, ab, "BTG");

        abruf.Ab.Should().Be(new DateTimeOffset(2024, 12, 30, 0, 0, 0, TimeSpan.Zero));
        abruf.Hinweise.Should().HaveCount(2);
        abruf.Hinweise[0].Should().Contain("30.12.2024").And.Contain("Datei");
        abruf.Hinweise[1].Should().Contain("BTG");
        // Der zweite Coin fängt gleich beim gefundenen Tag an.
        boerse.Anfragen.Count(a => a.RequestUri!.AbsolutePath == "/v4/eth/account/ledger").Should().Be(1);
    }

    private static DateTimeOffset Beginn(Uri u) => DateTimeOffset.Parse(HttpUtility.ParseQueryString(u.Query)["datetime_start"]!, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task MehrereSeiten_WerdenAlleGeholt()
    {
        var (abruf, _, _) = await Lies((u, _) => u.AbsolutePath == "/v4/btc/account/ledger" ? (200, u.Query.Contains("page=2") ? Seite(2, 2, Kauf) : Seite(1, 2, Verkauf)) : null);

        abruf.Funde.Should().HaveCount(2);
    }

    [Fact]
    public async Task Kontostand_OhneNull_UndAngabenZumBankkontoWerdenNichtAufgehoben()
    {
        var (abruf, _, _) = await Lies((_, _) => null);

        abruf.Kontostand.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["BTC"] = 0.5m, ["EUR"] = 12.5m });
        abruf.OhneHeute.Should().BeTrue();
        Encoding.UTF8.GetString(abruf.Original).Should().Contain("balances").And.NotContain("geheime-kennung");
    }

    [Fact]
    public async Task Anfragen_SindUnterschriebenUndNurLesend()
    {
        var (_, boerse, _) = await Lies((_, _) => null);

        boerse.Anfragen.Should().OnlyContain(a => a.Method == HttpMethod.Get && a.RequestUri!.Host == "api.bitcoin.de");
        var zahlen = boerse.Anfragen.Select(a => long.Parse(a.Headers.GetValues("X-API-NONCE").Single())).ToList();
        zahlen.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
        var letzte = boerse.Anfragen[^1];
        var text = $"GET#{letzte.RequestUri!.AbsoluteUri}#schluessel#{zahlen[^1]}#d41d8cd98f00b204e9800998ecf8427e";
        letzte.Headers.GetValues("X-API-SIGNATURE").Single().Should().Be(Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("geheim"), Encoding.UTF8.GetBytes(text))));
    }

    [Fact]
    public async Task ZuWenigGuthaben_WartetVorDerNaechstenAbfrage()
    {
        var (_, _, uhr) = await Lies((u, _) => u.AbsolutePath == "/v4/account" ? (200, """{"data":{"balances":{"btc":{"total_amount":"1"}}},"credits":1}""") : null);

        uhr.Gewartet.Should().Contain(TimeSpan.FromSeconds(3));
    }

    [Theory]
    [InlineData("createOrder")]
    [InlineData("executeTrade")]
    [InlineData("createWithdrawal")]
    [InlineData("neuesRecht")]
    public async Task SchluesselMitMehrAlsLeserecht_WirdAbgelehnt(string recht)
        => await FluentActions.Awaiting(() => Lies((u, _) => u.AbsolutePath == "/v4/permissions" ? (200, $$"""{"permissions":["showAccountInfo","showAccountLedger","{{recht}}"]}""") : null))
            .Should().ThrowAsync<Boersenfehler>().WithMessage($"*mehr als lesen*{recht}*");

    [Theory]
    [InlineData(3, "*nimmt diesen Schlüssel nicht an*")]
    [InlineData(5, "*geheime Schlüssel passt nicht*")]
    [InlineData(14, "*showPermissions*")]
    [InlineData(94, "*IP-Adressen*")]
    [InlineData(12, "*Code 12*")]
    public async Task Ablehnung_KommtAlsVerstaendlicherSatz(int code, string text)
        => await FluentActions.Awaiting(() => Lies((_, _) => (400, Fehler(code)))).Should().ThrowAsync<Boersenfehler>().WithMessage(text);

    [Fact]
    public async Task AntwortOhneListe_GiltNichtAlsLeererAuszug()
        => await FluentActions.Awaiting(() => Lies((u, _) => u.AbsolutePath.EndsWith("/ledger", StringComparison.Ordinal) ? (200, """{"credits":20}""") : null)).Should().ThrowAsync<FormatException>();
}
