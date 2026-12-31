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
    public async Task AlteDateiNochEinmal_ErgaenztNurDieFehlendenAdressen()
    {
        var zeile = _daten.Zeilen().Transaktionen.First(t => t.Wallet == Binance && t.Eingang && t.Adresse is null && t.Kommentar == "Staking");
        var bestand = Bestand(zeile.Symbol);
        Gelesen Mit(string adresse) => Datei(Fund.Ein(zeile.Zeit, zeile.Symbol, zeile.Netto, null, "Staking", Einstufung.OhneKosten).An(adresse));
        string? Jetzt() => _daten.Zeilen().Transaktionen.Single(t => t.Id == zeile.Id).Adresse;

        var vorschau = _dienst.Pruefe(Binance, [Mit("adresse-1")], []);
        vorschau.NeueAdressen.Should().Be(1);
        Jetzt().Should().BeNull("gespeichert wird erst auf Wunsch");

        (await _dienst.SpeichereAsync(vorschau.Id, [], default)).Should().Be(new Importergebnis("", 0, 0, 0, 1));
        Jetzt().Should().Be("adresse-1");
        Bestand(zeile.Symbol).Should().Be(bestand);
        _daten.Importbuch().Importe.Should().BeEmpty();

        // Was schon eine Adresse hat, wird nicht überschrieben.
        _dienst.Pruefe(Binance, [Mit("adresse-2")], []).NeueAdressen.Should().Be(0);
    }

    [Fact]
    public async Task Berichtigen_AendertNurDieAbgegebeneMengeUndLaesstSichZuruecknehmen()
    {
        var vorschau = _dienst.Pruefe(Binance, [Datei(Fund.Tausch(Am(2026, 2, 1), "USDC", 100m, "SOL", 1m, []))], []);
        await _dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default);
        var id = Uebernehmer.HandelId(_daten.Importbuch().Importe.Single().Handel.Single().Id);
        var (usdc, sol) = (Bestand("USDC"), Bestand("SOL"));

        await _dienst.BerichtigeAsync(id, 90m, "Mehr war nicht da.", default);
        Bestand("USDC").Should().Be(usdc + 10m);
        Bestand("SOL").Should().Be(sol);
        _daten.Lade().Uebernahme.Vorgaenge.Single(v => v.Id == id).Notiz.Should().Be("Berichtigt, laut Liste 100 USDC. Mehr war nicht da.");
        _daten.Importbuch().Importe.Single().Handel.Single().VonMenge.Should().Be(100m, "die Zeile selbst bleibt");

        await _dienst.BerichtigeAsync(id, null, null, default);
        Bestand("USDC").Should().Be(usdc);

        await _dienst.BerichtigeAsync(id, 90m, "Mehr war nicht da.", default);
        _dienst.Verwirf(vorschau.Id);
        _daten.Importbuch().Berichtigungen.Should().BeEmpty();
    }

    [Theory]
    [InlineData("X1", 1, "Grund")]
    [InlineData("H1", 0, "Grund")]
    [InlineData("H1", 1, " ")]
    public async Task Berichtigen_LehntUnpassendesAb(string id, int menge, string grund)
    {
        var handel = _daten.Zeilen().Handel.First(h => h.VonSymbol != "EUR");
        var ziel = id == "H1" ? Uebernehmer.HandelId(handel.Id) : id;
        await _dienst.Invoking(d => d.BerichtigeAsync(ziel, menge, grund, default)).Should().ThrowAsync<Importablehnung>();
    }

    [Fact]
    public async Task Berichtigen_LaesstDenBezahltenBetragEinesKaufsStehen()
    {
        var kauf = _daten.Zeilen().Handel.First(h => h.VonSymbol == "EUR");
        await _dienst.Invoking(d => d.BerichtigeAsync(Uebernehmer.HandelId(kauf.Id), 1m, "Grund", default)).Should().ThrowAsync<Importablehnung>();
    }

    [Fact]
    public void Frage_LaesstSichAbhakenUndWiederOeffnen()
    {
        var titel = _daten.Lade().Entscheidungen.OffenePunkte.Single().Titel;

        _dienst.SetzeFrage(titel, true);
        var antwort = Klaerung.Erstelle(_daten.Lade(), new Kursliste(DateTimeOffset.UnixEpoch, new Dictionary<string, decimal>()));
        antwort.Notizen.Should().BeEmpty();
        antwort.ErledigteNotizen.Single().Titel.Should().Be(titel);

        _dienst.SetzeFrage(titel, false);
        _daten.Lade().Entscheidungen.OffenePunkte.Should().ContainSingle();
        _dienst.Invoking(d => d.SetzeFrage("gibt es nicht", true)).Should().Throw<Importablehnung>();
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

        // Auch danach lässt sich noch etwas anderes festlegen.
        await _dienst.OrdneEinAsync(id, Einstufung.Geschenk, null, default);
        await _dienst.OrdneEinAsync(id, null, null, default);
        _daten.Lade().Uebernahme.Klaerfaelle.Should().Contain(k => Uebernehmer.TransaktionId(k.Zeile.Id) == id);
    }

    [Fact]
    public async Task WegUeberEineAlteBoerse_LaesstSichFestlegen()
    {
        // Es ging an ein anderes Wallet als zuerst gedacht; dort blieb beim Handeln weniger übrig, und dieser Rest kam zurück.
        var vorschau = _dienst.Pruefe(Binance, [Datei(Fund.Aus(Am(2026, 2, 1), "SOL", 2m, 0m, null, null), Fund.Ein(Am(2026, 3, 1), "SOL", 1.5m, null, null))], []);
        await _dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default);
        var ids = _daten.Importbuch().Importe.Single().Transaktionen.Select(t => Uebernehmer.TransaktionId(t.Id)).ToList();
        var (falsch, boerse) = (_dienst.LegeWalletAn("PC", "Anna"), _dienst.LegeWalletAn("Alte Börse", "Anna"));
        decimal Dort(string wallet) => _daten.Lade().Ergebnis.Bestand.Where(p => p.Wallet == wallet && p.Symbol == "SOL").Sum(p => p.Menge);
        foreach (var id in ids)
            await _dienst.OrdneEinAsync(id, null, falsch, default);
        Dort(falsch).Should().Be(0.5m);

        foreach (var id in ids)
            await _dienst.OrdneEinAsync(id, null, boerse, default);
        (Dort(falsch), Dort(boerse)).Should().Be((0m, 0.5m));
        Vorgangsliste.Erstelle(_daten.Lade()).Where(z => ids.Contains(z.Id)).Select(z => z.Gegenwallet).Should()
            .BeEquivalentTo([new GenanntesWallet(boerse, true, Binance), new GenanntesWallet(boerse, false, Binance)]);

        var verlust = new Eigeneintrag(boerse, false, new DateOnly(2026, 3, 1), new TimeOnly(12, 30), "sol", 0.5m, 0m, Einstufung.Verloren, null, "Beim Handeln verloren", null, null);
        var ergebnis = await _dienst.TrageEinAsync(verlust, default);
        Dort(boerse).Should().Be(0m);
        Vorgangsliste.Erstelle(_daten.Lade()).Single(z => z.Notiz == "Beim Handeln verloren").Should().Match<Vorgangszeile>(z => z.Art == Vorgangsart.Verloren && !z.Steuerpflichtig);
        await FluentActions.Awaiting(() => _dienst.TrageEinAsync(verlust, default)).Should().ThrowAsync<Importablehnung>().WithMessage("*gibt es*schon*");

        _dienst.Verwirf(ergebnis.Id);
        Dort(boerse).Should().Be(0.5m);
    }

    [Fact]
    public async Task OffenerWeg_WirdGefundenUndLaesstSichAufDreiArtenSchliessen()
    {
        var kurse = await _daten.LadeAsync(default);
        IReadOnlyList<OffenerWeg> Offen(string wallet) => Klaerung.Erstelle(_daten.Lade(), kurse, _daten.Importbuch(), _daten.Zeilen()).OffeneWege.Where(w => w.Wallet == wallet).ToList();
        var vorschau = _dienst.Pruefe(Binance, [Datei(Fund.Aus(Am(2026, 2, 1), "SOL", 2m, 0m, null, null))], []);
        await _dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default);
        var id = Uebernehmer.TransaktionId(_daten.Importbuch().Importe.Single().Transaktionen.Single().Id);
        var (alt, neu) = (_dienst.LegeWalletAn("Alte Börse", "Anna"), _dienst.LegeWalletAn("Neue Börse", "Anna"));

        // Zuerst gilt es als verloren, dann doch als Überweisung an ein eigenes Wallet, von dem es keine Liste gibt.
        await _dienst.OrdneEinAsync(id, Einstufung.Verloren, null, default);
        Vorgangsliste.Finde(_daten.Lade(), id)!.Gegenwallet.Should().Be(new GenanntesWallet(null, true, Binance));
        Offen(alt).Should().BeEmpty();
        await _dienst.OrdneEinAsync(id, null, alt, default);
        var rest = Offen(alt).Should().ContainSingle().Which;
        rest.Should().Match<OffenerWeg>(w => w.Art == OffenerWegArt.Rest && w.Menge == 2m && w.Tag == new DateOnly(2026, 2, 1) && w.Uhrzeit == new TimeOnly(13, 1));

        // Verbunden: Die Coins liegen jetzt im nächsten Wallet, und dort ist der Weg offen.
        Eigeneintrag Aus(OffenerWeg w, Einstufung? was, string? wohin) => new(w.Wallet, false, w.Tag, w.Uhrzeit, w.Symbol, w.Menge, 0m, was, wohin, null, null, null);
        await _dienst.TrageEinAsync(Aus(rest, null, neu), default);
        Offen(alt).Should().BeEmpty();
        var weiter = Offen(neu).Should().ContainSingle().Which;

        // Nachgesehen und bestätigt.
        var staende = new Standdienst(_daten, _daten, TimeProvider.System);
        staende.Merke(neu, new DateOnly(2026, 3, 1), [new Coinmenge("SOL", 2m)], null);
        Offen(neu).Should().BeEmpty();
        staende.Entferne(_daten.Importbuch().Staende.Single(s => s.Wallet == neu).Id);

        // Als Ausgang markiert.
        await _dienst.TrageEinAsync(Aus(weiter, Einstufung.Verloren, null), default);
        Offen(neu).Should().BeEmpty();
        _daten.Lade().Ergebnis.Bestand.Should().NotContain(p => p.Wallet == neu);
    }

    [Fact]
    public async Task FehlenderEingang_StehtEinmalDaUndLaesstSichErgaenzen()
    {
        var kurse = await _daten.LadeAsync(default);
        Klaerungsantwort Lage() => Klaerung.Erstelle(_daten.Lade(), kurse, _daten.Importbuch(), _daten.Zeilen());
        var vorschau = _dienst.Pruefe(Binance, [Datei(Fund.Tausch(Am(2026, 2, 1), "SOL", Bestand("SOL") + 3m, "EUR", 9000m, []))], []);
        await _dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default);

        var fehlt = Lage().OffeneWege.Single(w => w.Art == OffenerWegArt.Fehlt && w.Symbol == "SOL");
        fehlt.Menge.Should().Be(3m);
        Lage().Offen.Should().NotContain(p => p.VorgangId == fehlt.VorgangId && p.Art == KlaerungArt.BestandReichtNicht);

        await _dienst.TrageEinAsync(new(fehlt.Wallet, true, fehlt.Tag, fehlt.Uhrzeit, "SOL", 3m, 0m, Einstufung.OhneKosten, null, "Airdrop", null, null), default);
        Lage().OffeneWege.Should().NotContain(w => w.VorgangId == fehlt.VorgangId);
    }

    [Fact]
    public async Task EigenerEintragUndStand_UebernehmenDieVorhandeneSchreibweise()
    {
        var vorschau = _dienst.Pruefe(Binance, [Datei(Fund.Ein(Am(2026, 2, 1), "MiniCoin", 5m, null, null, Einstufung.OhneKosten))], []);
        await _dienst.SpeichereAsync(vorschau.Id, Neue(vorschau), default);

        await _dienst.TrageEinAsync(new(Binance, true, new DateOnly(2026, 3, 1), new TimeOnly(12, 0), "MINICOIN", 2m, 0m, Einstufung.OhneKosten, null, null, null, null), default);
        var coins = _daten.Lade().Ergebnis.Bestand.Where(p => p.Symbol.Equals("minicoin", StringComparison.OrdinalIgnoreCase)).ToList();
        coins.Should().OnlyContain(p => p.Symbol == "MiniCoin");
        coins.Sum(p => p.Menge).Should().Be(7m);

        var staende = new Standdienst(_daten, _daten, TimeProvider.System);
        staende.Merke(Binance, new DateOnly(2026, 3, 2), [new Coinmenge(" minicoin ", 7m)], null);
        staende.Uebersicht().Single(w => w.Wallet == Binance).Staende.Single(s => s.Tag == new DateOnly(2026, 3, 2)).Coins.Where(c => c.Echt is not null).Should().Equal(new Coinvergleich("MiniCoin", 7m, 7m, true));

        // Unbekannte Kürzel stehen groß, und stehen beide Schreibweisen in den Daten, gilt die eingegebene.
        var daten = _daten.Zeilen();
        Kuerzel.Lies("neu", daten).Should().Be("NEU");
        Kuerzel.Lies(null, daten).Should().BeEmpty();
        Kuerzel.Lies("MINICOIN", daten with { Transaktionen = [.. daten.Transaktionen, daten.Transaktionen[0] with { Symbol = "MINICOIN" }] }).Should().Be("MINICOIN");
    }

    [Fact]
    public async Task EigenerEintrag_BrauchtSinnvolleAngaben()
    {
        var gut = new Eigeneintrag(Binance, false, new DateOnly(2026, 3, 1), new TimeOnly(12, 0), "SOL", 1m, 0.1m, Einstufung.Verloren, null, null, null, null);
        foreach (var falsch in new[]
        {
            gut with { Coin = "EUR" }, gut with { Coin = null }, gut with { Menge = 0m }, gut with { Gebuehr = -1m }, gut with { Tag = new DateOnly(2008, 1, 1) }, gut with { Tag = new DateOnly(2999, 1, 1) },
            gut with { Einstufung = null }, gut with { Einstufung = Einstufung.OhneKosten }, gut with { Gegenwallet = "bert_broker" }, gut with { Einstufung = null, Gegenwallet = Binance },
            gut with { Wallet = "gibt es nicht" }, gut with { Eingang = true, Einstufung = Einstufung.Unbelegt }, gut with { Kommentar = new string('x', 301) }
        })
            await FluentActions.Awaiting(() => _dienst.TrageEinAsync(falsch, default)).Should().ThrowAsync<Importablehnung>(falsch.ToString());
        _daten.Importbuch().Importe.Should().BeEmpty();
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

        ordner.Merke("w", new Boersenzugang("offen", "geheim", Am(2026, 1, 1)));

        new LokalerOrdner(_ordner).Zugang("w")!.Schluessel.Should().Be("offen");
        ordner.Abzug().Dateien.Select(d => d.Name).Should().Contain("daten.json").And.NotContain("binance.json");
        ordner.Merke("w", null);
        ordner.Zugang("w").Should().BeNull();
    }
}
