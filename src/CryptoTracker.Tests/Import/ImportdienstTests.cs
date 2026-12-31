using CryptoTracker.Application;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain.Uebernahme;
using CryptoTracker.Infrastructure;
using FluentAssertions;

namespace CryptoTracker.Tests.Import;

/// <summary>Läuft auf den erfundenen Beispieldaten oder einem Wegwerfordner.</summary>
public sealed class ImportdienstTests : IDisposable
{
    private const string Binance = "anna_binance";
    private readonly Beispieldaten _daten = new();
    private readonly Importdienst _dienst;
    private readonly string _ordner = Directory.CreateTempSubdirectory("cryptotracker-test-").FullName;

    public ImportdienstTests() => _dienst = new Importdienst(_daten, _daten, _daten, TimeProvider.System);

    public void Dispose() => Directory.Delete(_ordner, true);

    private static DateTimeOffset Am(int jahr, int monat, int tag, int stunde = 12) => new(jahr, monat, tag, stunde, 0, 0, TimeSpan.Zero);
    private static Gelesen Datei(params Fund[] funde) => new("a.csv", "Binance", "Handel", 1, funde);
    private static HashSet<int> Neue(Importvorschau v) => v.Zeilen.Where(z => z.Zustand == Zeilenzustand.Neu).Select(z => z.Nr).ToHashSet();
    private decimal Bestand(string coin) => _daten.Lade().Ergebnis.Bestand.Where(p => p.Wallet == Binance && p.Symbol == coin).Sum(p => p.Menge);

    [Fact]
    public async Task Import_KommtErstMitDerBestaetigungDazuUndLaesstSichZuruecknehmen()
    {
        var vorher = Bestand("SOL");
        var vorschau = _dienst.Pruefe(Binance, [Datei(
            Fund.Tausch(Am(2024, 11, 22), "SOL", 20m, "EUR", 4600m, []),
            Fund.Tausch(Am(2026, 2, 1), "USDC", 100m, "SOL", 1m, []))], []);

        vorschau.Zeilen.Select(z => z.Zustand).Should().Equal(Zeilenzustand.Vorhanden, Zeilenzustand.Neu);
        vorschau.Bestand.Single(b => b.Symbol == "SOL").Should().Be(new Walletbestand("SOL", vorher, vorher + 1m, null));
        Bestand("SOL").Should().Be(vorher);

        var ergebnis = await _dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default);
        Bestand("SOL").Should().Be(vorher + 1m);
        ergebnis.Gespeichert.Should().Be(1);

        _dienst.Verwirf(ergebnis.Id);
        Bestand("SOL").Should().Be(vorher);
    }

    [Fact]
    public async Task DieselbeDateiEinZweitesMal_BringtNichtsNeues()
    {
        var datei = Datei(Fund.Tausch(Am(2026, 2, 1), "USDC", 100m, "SOL", 1m, []), Fund.Ein(Am(2026, 2, 2), "SOL", 0.1m, null, "Staking", Einstufung.OhneKosten));
        var erste = _dienst.Pruefe(Binance, [datei], []);
        await _dienst.SpeichereAsync(erste.Id, Neue(erste), default);

        _dienst.Pruefe(Binance, [datei], []).Zeilen.Should().OnlyContain(z => z.Zustand == Zeilenzustand.Vorhanden);
        // Eine alte Vorschau würde alles doppelt anlegen.
        await FluentActions.Awaiting(() => _dienst.SpeichereAsync(erste.Id, Neue(erste), default)).Should().ThrowAsync<Importablehnung>();
    }

    [Fact]
    public void DieselbeBewegungInZweiDateien_ZaehltEinmal()
    {
        var auszug = new Gelesen("auszug.csv", "Binance", "Kontoauszug", 9, [Fund.Aus(Am(2026, 2, 1), "SOL", 2m, 0m, null, null) with { Vorbehalt = "Gebühr unklar" }]);
        var liste = new Gelesen("liste.csv", "Binance", "Auszahlungen", 1, [Fund.Aus(Am(2026, 2, 1), "SOL", 1.99m, 0.01m, "h", null)]);

        _dienst.Pruefe(Binance, [auszug, liste], []).Zeilen.Select(z => (z.Datei, z.Zustand)).Should().Equal(("liste.csv", Zeilenzustand.Neu), ("auszug.csv", Zeilenzustand.Vorhanden));
    }

    [Fact]
    public async Task NurVorgelegteZeilen_LassenSichSpeichern()
    {
        var vorschau = _dienst.Pruefe(Binance, [Datei(Fund.Tausch(Am(2024, 11, 22), "SOL", 20m, "EUR", 4600m, []))], []);

        await FluentActions.Awaiting(() => _dienst.SpeichereAsync(vorschau.Id, [0, 99], default)).Should().ThrowAsync<Importablehnung>().WithMessage("*keine Zeile*");
    }

    [Fact]
    public async Task FestgeschriebenesJahr_BleibtUnveraendert()
    {
        var grundlage = _daten.Lade();
        var datei = new Ablagedatei("x", "");
        _daten.Aendere((Zuordnungsbuch b) => b.Mit(new Jahreseintrag("Anna", 2024, Am(2025, 1, 2), new Jahresabschluss(1, Nachweis.Erstelle(grundlage, "Anna", 2024).Ergebnis, "", datei, datei), null)));
        var vorschau = _dienst.Pruefe(Binance, [Datei(Fund.Tausch(Am(2024, 5, 1), "USDC", 100m, "SOL", 1m, []))], []);

        vorschau.Sperre.Should().Contain("2024");
        await FluentActions.Awaiting(() => _dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default)).Should().ThrowAsync<Importablehnung>();
        _daten.Importbuch().Importe.Should().BeEmpty();
    }

    [Fact]
    public async Task Zeitraum_GiltAuchMitEinemEinzigenEintragUndVerschwindetMitDemImport()
    {
        const string wallet = "bert_broker";
        Walletabdeckung Abdeckung() => _dienst.Abdeckung().Wallets.Single(w => w.Wallet == wallet);
        var luecke = Abdeckung().Luecken.Should().ContainSingle().Subject;
        luecke.Von.Should().Be(new DateOnly(2023, 1, 4));
        luecke.Eintraege.Should().Be(3);

        var vorschau = _dienst.Pruefe(wallet, [Datei(Fund.Tausch(Am(2024, 2, 2), "EUR", 10m, "ADA", 20m, []))], []);
        var ergebnis = await _dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default, new Zeitraum(new DateOnly(2024, 1, 1), new DateOnly(2025, 12, 31)));

        Abdeckung().Luecken.Select(l => (l.Von, l.Bis, l.Eintraege)).Should().StartWith((new DateOnly(2023, 1, 4), new DateOnly(2023, 12, 31), 3))
            .And.HaveCount(2).And.Contain(l => l.Von == new DateOnly(2026, 1, 1) && l.Eintraege == 0);

        _dienst.Verwirf(ergebnis.Id);
        Abdeckung().Vollstaendig.Should().BeEmpty();
    }

    [Fact]
    public void Zeitraeume_DieAneinanderAnschliessen_ZaehlenAlsEiner()
        => Zeitraeume.Vereine([
            new Zeitraum(new DateOnly(2024, 1, 1), new DateOnly(2024, 12, 31)), new Zeitraum(new DateOnly(2023, 1, 1), new DateOnly(2023, 12, 31)),
            new Zeitraum(new DateOnly(2023, 5, 1), new DateOnly(2023, 6, 1)), new Zeitraum(new DateOnly(2025, 2, 1), new DateOnly(2025, 3, 1))])
            .Should().Equal(new Zeitraum(new DateOnly(2023, 1, 1), new DateOnly(2024, 12, 31)), new Zeitraum(new DateOnly(2025, 2, 1), new DateOnly(2025, 3, 1)));

    [Fact]
    public void Zeitraum_InDerZukunftOderVerkehrt_WirdAbgelehnt()
    {
        var heute = DateOnly.FromDateTime(DateTime.UtcNow);
        FluentActions.Invoking(() => _dienst.MerkeZeitraum(Binance, new Zeitraum(heute, heute.AddDays(3)))).Should().Throw<Importablehnung>().WithMessage("*heute*");
        FluentActions.Invoking(() => _dienst.MerkeZeitraum(Binance, new Zeitraum(heute, heute.AddDays(-3)))).Should().Throw<Importablehnung>().WithMessage("*vor dem Anfang*");
        FluentActions.Invoking(() => _dienst.MerkeZeitraum("gibt es nicht", new Zeitraum(heute, heute))).Should().Throw<Importablehnung>();
    }

    [Fact]
    public void OhneListe_ZaehltNichtsAlsFehlend()
    {
        _dienst.SetzeListe("bert_broker", false);
        _dienst.Abdeckung().Wallets.Single(w => w.Wallet == "bert_broker").Should().Match<Walletabdeckung>(w => w.OhneListe && w.Luecken.Count == 0);
        _dienst.SetzeListe("bert_broker", true);
        _dienst.Abdeckung().Wallets.Single(w => w.Wallet == "bert_broker").Luecken.Should().NotBeEmpty();
    }

    [Fact]
    public void FalschesWallet_WirdBemerkt()
        => _dienst.Pruefe("bert_marktplatz", [Datei(Fund.Tausch(Am(2024, 11, 22), "SOL", 20m, "EUR", 4600m, []))], []).Hinweise.Should().HaveCount(2)
            .And.Contain(h => h.Contains("kommt von Binance")).And.Contain(h => h.Contains("gibt es schon bei Binance von Anna"));

    [Fact]
    public async Task Einordnen_VerbindetMitDemEigenenWalletUndLaesstSichOeffnen()
    {
        var vorschau = _dienst.Pruefe(Binance, [Datei(Fund.Aus(Am(2026, 2, 1), "SOL", 2m, 0m, null, null))], []);
        var ergebnis = await _dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default);
        ergebnis.Einzuordnen.Should().Be(1);
        var id = Uebernehmer.TransaktionId(_daten.Importbuch().Importe.Single().Transaktionen.Single().Id);

        await FluentActions.Awaiting(() => _dienst.OrdneEinAsync(id, Einstufung.OhneKosten, null, default)).Should().ThrowAsync<Importablehnung>();
        var ziel = _dienst.LegeWalletAn("Neues Ledger", "Anna");
        await _dienst.OrdneEinAsync(id, null, ziel, default);

        _daten.Lade().Ergebnis.Bestand.Where(p => p.Wallet == ziel).Sum(p => p.Menge).Should().Be(2m);
        // Wird die Liste dieses Wallets später eingelesen, ist die Gegenseite schon da.
        _dienst.Pruefe(ziel, [Datei(Fund.Ein(Am(2026, 2, 1, 12), "SOL", 2m, "h", null))], []).Zeilen.Single().Zustand.Should().Be(Zeilenzustand.Vorhanden);

        await _dienst.OrdneEinAsync(id, null, null, default);
        _daten.Lade().Uebernahme.Klaerfaelle.Should().Contain(k => Uebernehmer.TransaktionId(k.Zeile.Id) == id);
    }

    [Fact]
    public async Task Ordner_BehaeltImporteNachDemNeustartUndRuehrtDieAltenDatenNichtAn()
    {
        const string alteDaten = """{ "Handel": [], "Transaktionen": [] }""";
        File.WriteAllText(Path.Combine(_ordner, "daten.json"), alteDaten);
        // Dieses Wallet speichert seine Zeiten seit jeher als Ortszeit.
        File.WriteAllText(Path.Combine(_ordner, "entscheidungen.json"), """{ "Wallets": [ { "Name": "w", "Person": "Anna" } ], "Ortszeit": [ "w" ] }""");
        var ordner = new LokalerOrdner(_ordner);
        var dienst = new Importdienst(ordner, ordner, _daten, TimeProvider.System);
        var datei = Datei(Fund.Tausch(Am(2024, 7, 1, 10), "EUR", 100m, "BTC", 0.01m, []));

        var vorschau = dienst.Pruefe("w", [datei], [new Abzugsdatei("../a.csv", [1, 2, 3])]);
        await dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default);

        vorschau.Zeilen.Single().Zeit.Should().Be(Am(2024, 7, 1, 10));
        var neu = new LokalerOrdner(_ordner);
        neu.Importbuch().Importe.Single().Handel.Single().Zeit.Should().Be(Am(2024, 7, 1, 12));
        neu.Lade().Ergebnis.Bestand.Sum(p => p.Menge).Should().Be(0.01m);
        File.ReadAllText(Path.Combine(_ordner, "daten.json")).Should().Be(alteDaten);
        Directory.EnumerateFiles(Path.Combine(_ordner, "importe")).Should().ContainSingle();
        new Importdienst(neu, neu, _daten, TimeProvider.System).Pruefe("w", [datei], []).Zeilen.Single().Zustand.Should().Be(Zeilenzustand.Vorhanden);
    }

    [Fact]
    public void Binanceschluessel_KommtNichtInDieSicherung()
    {
        File.WriteAllText(Path.Combine(_ordner, "daten.json"), """{ "Handel": [], "Transaktionen": [] }""");
        File.WriteAllText(Path.Combine(_ordner, "entscheidungen.json"), """{ "Wallets": [] }""");
        var ordner = new LokalerOrdner(_ordner);

        ordner.Merke("w", new Binancezugang("offen", "geheim", Am(2026, 1, 1)));

        new LokalerOrdner(_ordner).Zugang("w")!.Schluessel.Should().Be("offen");
        ordner.Abzug().Dateien.Select(d => d.Name).Should().Contain("daten.json").And.NotContain("binance.json");
        ordner.Merke("w", null);
        ordner.Zugang("w").Should().BeNull();
    }
}
