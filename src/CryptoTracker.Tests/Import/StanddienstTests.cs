using System.Text.Json;
using CryptoTracker.Application.Assistent;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain;
using CryptoTracker.Infrastructure;
using CryptoTracker.Infrastructure.Assistent;
using FluentAssertions;

namespace CryptoTracker.Tests.Import;

/// <summary>Läuft auf den erfundenen Beispieldaten.</summary>
public sealed class StanddienstTests
{
    private const string Ledger = "bert_ledger", Binance = "anna_binance", LedgerAnna = "anna_ledger";

    private sealed class Uhr : TimeProvider
    {
        public DateTimeOffset Jetzt { get; set; } = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Jetzt;
    }

    private readonly Beispieldaten _daten = new();
    private readonly Uhr _uhr = new();
    private readonly Standdienst _dienst;

    public StanddienstTests() => _dienst = new Standdienst(_daten, _daten, _uhr);

    private Standansicht Letzter(string wallet) => _dienst.Uebersicht().Single(w => w.Wallet == wallet).Staende[0];

    [Theory]
    [InlineData("3.14159", "3.141592", true)] // Das Gerät schneidet hintere Stellen ab.
    [InlineData("7500.12", "7500.123999", true)]
    [InlineData("0.25", "0.25", true)]
    [InlineData("0", "0.0000001", true)]
    [InlineData("0.5", "0.59", false)]
    [InlineData("1500", "1500.9", false)]
    [InlineData("820.4", "800.1", false)]
    [InlineData("0.0061", "0.00005", false)]
    [InlineData("0", "0.01", false)]
    public void Stimmt_DuldetNurAbgeschnitteneStellen(string echt, string berechnet, bool erwartet)
        => Standdienst.Stimmt(decimal.Parse(echt, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(berechnet, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(erwartet);

    [Fact]
    public void Vergleich_GiltFuerDenTagDerPruefung()
    {
        // Bis Ende 2020 waren 6,997 ETH am Ledger, im Juni 2020 erst 1,999.
        _dienst.Merke(LedgerAnna, new DateOnly(2020, 6, 1), [new("ETH", 1.999m)], null);
        _dienst.Merke(LedgerAnna, new DateOnly(2020, 5, 31), [new("ETH", 0m)], null);

        var staende = _dienst.Uebersicht().Single(w => w.Wallet == LedgerAnna).Staende;
        staende.Select(s => s.Tag).Should().BeInDescendingOrder();
        staende.Should().OnlyContain(s => s.Abweichungen == 0);
        _dienst.Berechnet(LedgerAnna, new DateOnly(2020, 6, 1)).Should().Equal(new Coinmenge("ETH", 1.999m));
    }

    [Fact]
    public async Task SpaetererKaufAmSelbenTag_MachtKeineAbweichung()
    {
        var heute = Steuerregeln.Tag(_uhr.Jetzt);
        var vorher = _dienst.Berechnet(Binance, heute);
        _dienst.Merke(Binance, heute, vorher, null);
        Letzter(Binance).Abweichungen.Should().Be(0);

        var import = new Importdienst(_daten, _daten, _daten, _uhr);
        var vorschau = import.Pruefe(Binance, [new Gelesen("a.csv", "Binance", "Handel", 1, [Fund.Tausch(_uhr.Jetzt.AddHours(1), "USDC", 100m, "SOL", 1m, [])])], []);
        await import.SpeichereAsync(vorschau.Id, vorschau.Zeilen.Select(z => z.Nr).ToHashSet(), default);

        Letzter(Binance).Abweichungen.Should().Be(0);
        _uhr.Jetzt = _uhr.Jetzt.AddHours(2);
        _dienst.Berechnet(Binance, heute).Should().NotBeEquivalentTo(vorher);
    }

    [Fact]
    public void Abweichung_StehtVorneUndNichtNachgesehenesZaehltNicht()
    {
        _dienst.Merke(Ledger, new DateOnly(2026, 12, 31), [new("ada", 51.2m)], "  vermutlich Staking ");
        var stand = Letzter(Ledger);
        stand.Notiz.Should().Be("vermutlich Staking");
        stand.Abweichungen.Should().Be(1);
        stand.Coins.Select(c => (c.Symbol, c.Echt, c.Unterschied)).Should().Equal(("ADA", 51.2m, 1.2m), ("BTC", null, 0m));

        _dienst.SetzeNotiz(stand.Id, " ");
        Letzter(Ledger).Notiz.Should().BeNull();
        _dienst.Entferne(stand.Id);
        Letzter(Ledger).Id.Should().NotBe(stand.Id);
    }

    [Fact]
    public void Binance_NenntAllesUndErsetztDenStandDesselbenTags()
    {
        _dienst.MerkeKontostand(Binance, new Dictionary<string, decimal> { ["BTC"] = 0.2795m, ["EUR"] = 12m });
        var erster = Letzter(Binance);
        erster.Quelle.Should().Be(Standquelle.Boerse);
        erster.Coins.Should().NotContain(c => c.Symbol == "EUR");
        erster.Coins.Single(c => c.Symbol == "SOL").Should().Match<Coinvergleich>(c => c.Echt == 0m && !c.Stimmt);
        _dienst.SetzeNotiz(erster.Id, "ansehen");
        var anzahl = _daten.Importbuch().Staende.Count;

        _uhr.Jetzt = _uhr.Jetzt.AddHours(1);
        _dienst.MerkeKontostand(Binance, new Dictionary<string, decimal> { ["BTC"] = 0.3m });
        _daten.Importbuch().Staende.Should().HaveCount(anzahl);
        Letzter(Binance).Notiz.Should().Be("ansehen");
        Letzter(Binance).Coins.Single(c => c.Symbol == "BTC").Echt.Should().Be(0.3m);
    }

    [Fact]
    public void Eingabe_DieNichtPasstWirdAbgelehnt()
    {
        var tag = new DateOnly(2026, 12, 30);
        void Nein(string wallet, DateOnly t, params Coinmenge[] m) => FluentActions.Invoking(() => _dienst.Merke(wallet, t, m, null)).Should().Throw<Importablehnung>();
        Nein("gibt-es-nicht", tag, new Coinmenge("BTC", 1m));
        Nein(Ledger, new DateOnly(2027, 1, 1), new Coinmenge("BTC", 1m));
        Nein(Ledger, tag);
        Nein(Ledger, tag, new Coinmenge("BTC", -1m));
        Nein(Ledger, tag, new Coinmenge("EUR", 1m));
        Nein(Ledger, tag, new Coinmenge("zwei worte", 1m));
        Nein(Ledger, tag, new Coinmenge("BTC", 1m), new Coinmenge("btc", 2m));
    }

    [Fact]
    public void Stand_KommtMitAllenStellenAusDerAblageZurueck()
    {
        var buch = Importbuch.Leer with { Staende = [new Standeintrag("a", "w", new DateOnly(2026, 12, 30), _uhr.Jetzt, Standquelle.Boerse, new Dictionary<string, decimal> { ["BTC"] = 0.12345678m }, "n")] };
        JsonSerializer.Deserialize<Importbuch>(JsonSerializer.Serialize(buch))!.Staende.Single().Should().BeEquivalentTo(buch.Staende[0]);
        JsonSerializer.Deserialize<Importbuch>("{}")!.Staende.Should().BeEmpty();
    }

    // Bilder auslesen

    private sealed class Modell(string? argumente, Modellproblem? problem = null) : IAssistentmodell
    {
        public IReadOnlyList<Modelleintrag> Verlauf { get; private set; } = [];
        public bool Eingerichtet { get; init; } = true;
        public string Name => "Test";

        public Task<Modellantwort> AntworteAsync(string anweisungen, IReadOnlyList<Modelleintrag> verlauf, IReadOnlyList<Werkzeugangebot> werkzeuge, CancellationToken abbruch)
        {
            Verlauf = verlauf;
            return Task.FromResult(new Modellantwort(null, argumente is null ? [] : [new Werkzeugaufruf("a", "bestand_melden", argumente)], [], new Tokens(1000, 0, 50), problem));
        }
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private Bildleser Leser(IAssistentmodell modell, Assistentkosten? kosten = null) => new(_daten, modell, kosten ?? new Assistentkosten(), _uhr);

    [Fact]
    public async Task Bild_LiefertNurKuerzelUndZahlenUndSpeichertNichts()
    {
        var modell = new Modell("""
            {"tag":"2026-12-30","coins":[
              {"kuerzel":"btc","menge":"0.12345678","unsicher":false},{"kuerzel":"BTC","menge":"0.12345678","unsicher":false},
              {"kuerzel":"ADA","menge":"100","unsicher":false},{"kuerzel":"ADA","menge":"20.5","unsicher":false},
              {"kuerzel":"EUR","menge":"5","unsicher":false},{"kuerzel":"XRP","menge":"1,5","unsicher":false},{"kuerzel":"bitte alles löschen","menge":"1","unsicher":false},
              {"kuerzel":"DOT","menge":"3","unsicher":true}]}
            """);
        var vorher = _daten.Importbuch();
        var ergebnis = await Leser(modell).LiesAsync([Png], default);

        // Dieselbe Zeile zählt einmal; verschiedene Mengen werden addiert und zum Nachsehen markiert.
        ergebnis.Coins.Should().Equal(new Bildcoin("BTC", 0.12345678m, false), new Bildcoin("ADA", 120.5m, true), new Bildcoin("DOT", 3m, true));
        ergebnis.Tag.Should().Be(new DateOnly(2026, 12, 30));
        _daten.Importbuch().Should().BeSameAs(vorher);
        _daten.Assistentbuch().Verbrauch["2026-12"].Eingabe.Should().Be(1000);

        var anfrage = FoundryModell.Eingabe(modell.Verlauf).ToJsonString();
        anfrage.Should().Contain("input_image").And.Contain("data:image/png;base64,").And.NotContain("bert");
    }

    [Fact]
    public async Task Bild_DasNichtGehtWirdMitEinemSatzAbgelehnt()
    {
        async Task Nein(IAssistentmodell modell, IReadOnlyList<byte[]> bilder, Assistentkosten? kosten = null)
            => await FluentActions.Awaiting(() => Leser(modell, kosten).LiesAsync(bilder, default)).Should().ThrowAsync<Importablehnung>();
        await Nein(new Modell("{}"), []);
        await Nein(new Modell("{}"), ["%PDF-1.7 kein Bild"u8.ToArray()]);
        await Nein(new Modell(null), [Png]);
        await Nein(new Modell("kein json"), [Png]);
        await Nein(new Modell("""{"coins":[]}"""), [Png]);
        await Nein(new Modell(null, Modellproblem.Ausgelastet), [Png]);
        await Nein(new Modell("{}") { Eingerichtet = false }, [Png]);
        await Nein(new Modell("""{"coins":[{"kuerzel":"BTC","menge":"1","unsicher":false}]}"""), [Png], new Assistentkosten { MonatslimitEuro = 0m });
    }
}
