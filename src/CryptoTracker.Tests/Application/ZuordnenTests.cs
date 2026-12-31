using CryptoTracker.Application;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;
using FluentAssertions;

namespace CryptoTracker.Tests.Application;

/// <summary>Alle Fälle sind erfunden.</summary>
public class ZuordnenTests
{
    private static readonly DateTimeOffset Heute = Am(2026, 12, 30);

    private static DateTimeOffset Am(int jahr, int monat, int tag) => new(jahr, monat, tag, 12, 0, 0, TimeSpan.Zero);

    private static Grundlage Aus(Zuordnungsbuch buch, params Vorgang[] vorgaenge)
    {
        var entscheidungen = new Entscheidungen { Wallets = [new("boerse", "Anna"), new("ledger", "Anna"), new("berts_ledger", "Bert")] };
        return new Grundlage(entscheidungen, new Uebernahmeergebnis(vorgaenge, [], []),
            Bestandsrechner.Berechne(entscheidungen.Wallets, vorgaenge, buch.Zuordnungen()), [], false) { Buch = buch };
    }

    /// <summary>Altbestand, zwei Käufe im Neubestand und ein Verkauf im Jahr 2022, vor dem Durchschnittspreis.</summary>
    private static readonly Vorgang[] DreiKaeufeEinVerkauf =
    [
        new Kauf("alt", Am(2019, 1, 1), "boerse", "BTC", 1m, 4000m),
        new Kauf("neu1", Am(2021, 5, 1), "boerse", "BTC", 1m, 40000m),
        new Kauf("neu2", Am(2022, 4, 1), "boerse", "BTC", 1m, 30000m),
        new Verkauf("v", Am(2022, 6, 1), "boerse", "BTC", 1m, 35000m)
    ];

    private static Zuordnungsbuch Buch(string vorgang, params Zuordnung[] teile)
        => Zuordnungsbuch.Leer.Mit(new Zuordnungseintrag(vorgang, Heute, teile, true, null));

    [Fact]
    public void Zeige_NenntAllesWasDaWarUndWasDieStandardregelGenommenHat()
    {
        var antwort = Zuordnen.Zeige(Aus(Zuordnungsbuch.Leer, DreiKaeufeEinVerkauf), "v")!;

        antwort.Posten.Select(p => (p.Id, p.Gewaehlt, p.Standard)).Should().Equal(("neu1", 1m, 1m), ("neu2", 0m, 0m), ("alt", 0m, 0m));
        antwort.Freigabe.Should().BeTrue();
        antwort.NurHerkunft.Should().BeFalse("2022 zählt noch jeder Kauf einzeln");
        antwort.Vorgang.Waehlbar.Should().BeTrue();
        antwort.Vorgang.Festgelegt.Should().BeFalse();
    }

    [Fact]
    public void WarumOhneWahl_NenntDenGrundOderNichts()
    {
        var grundlage = Aus(Zuordnungsbuch.Leer,
            new Kauf("a", Am(2022, 1, 1), "boerse", "ETH", 3m, 300m),
            new Verkauf("ein", Am(2022, 2, 1), "boerse", "ETH", 1m, 100m),
            new Kauf("b", Am(2022, 3, 1), "boerse", "ETH", 1m, 100m),
            new Verkauf("wahl", Am(2022, 4, 1), "boerse", "ETH", 1m, 100m),
            new Transfer("alles", Am(2022, 5, 1), "boerse", "ETH", 2m, "ledger", 2m),
            new Verkauf("nichts", Am(2022, 6, 1), "boerse", "ETH", 1m, 100m));

        var zeilen = Vorgangsliste.Erstelle(grundlage).ToDictionary(z => z.Id);

        zeilen["ein"].OhneWahl.Should().Be(OhneWahl.EinZugang);
        zeilen["wahl"].OhneWahl.Should().BeNull();
        zeilen["alles"].OhneWahl.Should().Be(OhneWahl.AllesWeg);
        zeilen["nichts"].OhneWahl.Should().Be(OhneWahl.NichtsErfasst);
        zeilen["a"].OhneWahl.Should().BeNull("bei einem Kauf geht nichts weg");
        zeilen.Values.Where(z => z.Waehlbar).Select(z => z.Id).Should().Equal("wahl");
    }

    [Fact]
    public void Entscheide_LehntAltbestandOhneFreigabeAb()
    {
        var grundlage = Aus(Zuordnungsbuch.Leer, DreiKaeufeEinVerkauf);

        var (eintrag, fehler) = Zuordnen.Entscheide(grundlage, "v", [new("alt", 1m)], false, null, Heute);
        var (mitFreigabe, _) = Zuordnen.Entscheide(grundlage, "v", [new("alt", 1m)], true, " Steuerfrei verkauft ", Heute);

        eintrag.Should().BeNull();
        fehler.Should().Contain("gesperrt");
        mitFreigabe!.Begruendung.Should().Be("Steuerfrei verkauft");
    }

    [Theory]
    [InlineData("neu1", "0.5", "noch nicht die ganze Menge")]
    [InlineData("neu1", "1.5", "weniger da")]
    [InlineData("neu1", "-1", "negativ")]
    [InlineData("gibt-es-nicht", "1", "geändert")]
    public void Entscheide_LehntEineUnpassendeMengeAb(string posten, string menge, string satz)
    {
        var (eintrag, fehler) = Zuordnen.Entscheide(
            Aus(Zuordnungsbuch.Leer, DreiKaeufeEinVerkauf), "v", [new(posten, decimal.Parse(menge, System.Globalization.CultureInfo.InvariantCulture))], true, null, Heute);

        eintrag.Should().BeNull();
        fehler.Should().Contain(satz);
    }

    [Fact]
    public void Entscheide_VerstehtAllesDavonAuchMitWenigerStellen()
    {
        var genau = 1m / 3m;
        var grundlage = Aus(Zuordnungsbuch.Leer,
            new Kauf("a", Am(2023, 1, 1), "boerse", "ETH", genau, 100m), new Kauf("b", Am(2023, 2, 1), "boerse", "ETH", 1m, 100m),
            new Verkauf("v", Am(2024, 1, 1), "boerse", "ETH", genau, 200m));

        var (eintrag, _) = Zuordnen.Entscheide(grundlage, "v", [new("a", (decimal)(double)genau)], false, null, Heute);

        eintrag!.Teile.Should().Equal(new Zuordnung("a", genau));
    }

    [Fact]
    public void Berechne_ZeigtSteuerUndBestandVorherUndNachherOhneZuSpeichern()
    {
        var grundlage = Aus(Zuordnungsbuch.Leer, DreiKaeufeEinVerkauf);

        var wirkung = Zuordnen.Berechne(grundlage, "v", [new("neu2", 1m)]);

        wirkung.Gewinn.Should().Be(5000m);
        wirkung.Jahre.Should().Equal(new Jahreswirkung("Anna", 2022, -5000m, 5000m, 0m, 1375m));
        wirkung.Bestand.Should().BeEmpty("der Neubestand bleibt gleich groß");
        grundlage.Buch.Eintraege.Should().BeEmpty();
        Zuordnen.Zeige(grundlage, "v")!.Posten.Single(p => p.Id == "neu1").Gewaehlt.Should().Be(1m);
    }

    [Fact]
    public void Berechne_ZeigtWennAltbestandVerlorenGeht()
    {
        var wirkung = Zuordnen.Berechne(Aus(Zuordnungsbuch.Leer, DreiKaeufeEinVerkauf), "v", [new("alt", 1m)]);

        wirkung.Bestand.Should().Equal(
            new Bestandswirkung("Anna", "BTC", Topf.Altbestand, 1m, 0m), new Bestandswirkung("Anna", "BTC", Topf.Neubestand, 1m, 2m));
        wirkung.Teile.Single().Behandlung.Should().Be(Behandlung.Steuerfrei);
    }

    [Fact]
    public void Berechne_NenntSpaetereZuordnungenDieDannNichtMehrPassen()
    {
        Vorgang[] vorgaenge = [.. DreiKaeufeEinVerkauf, new Verkauf("v2", Am(2022, 7, 1), "boerse", "BTC", 1m, 36000m)];

        var wirkung = Zuordnen.Berechne(Aus(Buch("v2", new Zuordnung("neu2", 1m)), vorgaenge), "v", [new("neu2", 1m)]);

        wirkung.PasstNichtMehr.Select(z => z.Id).Should().Equal("v2");
    }

    [Fact]
    public void Zuordnung_MeintNachEinerAenderungDavorNieAndereCoins()
    {
        // Beide Käufe gehen einzeln an den Ledger; später wird der erste davon verkauft.
        Vorgang[] vorgaenge =
        [
            new Kauf("a", Am(2021, 5, 1), "boerse", "ETH", 1m, 2000m), new Kauf("b", Am(2021, 6, 1), "boerse", "ETH", 1m, 3000m),
            new Transfer("t", Am(2021, 7, 1), "boerse", "ETH", 1m, "ledger", 1m), new Transfer("u", Am(2021, 8, 1), "boerse", "ETH", 1m, "ledger", 1m),
            new Verkauf("v", Am(2022, 6, 1), "ledger", "ETH", 1m, 2500m)
        ];
        var buch = Buch("v", new Zuordnung("t/a", 1m));
        Aus(buch, vorgaenge).Ergebnis.Hinweise.Should().BeEmpty();

        var geaendert = Aus(buch.Mit(new Zuordnungseintrag("t", Heute, [new("b", 1m)], false, null)), vorgaenge).Ergebnis;

        geaendert.Hinweise.Should().ContainSingle(h => h.Code == HinweisCode.ZuordnungPasstNicht && h.VorgangId == "v");
    }

    [Fact]
    public void Buch_BehaeltFruehereEntscheidungenUndKenntDenWegZurueck()
    {
        var buch = Buch("v", new Zuordnung("neu2", 1m)).Mit(new Zuordnungseintrag("v", Heute, null, false, null));

        var antwort = Zuordnen.Zeige(Aus(buch, DreiKaeufeEinVerkauf), "v")!;

        antwort.Eintrag.Should().BeNull();
        antwort.Verlauf.Should().HaveCount(2);
        antwort.Posten.Single(p => p.Gewaehlt > 0m).Id.Should().Be("neu1");
    }

    [Fact]
    public void Freigabe_BrauchtEsNichtImEigenenWalletAberAnEineAnderePerson()
    {
        var grundlage = Aus(Zuordnungsbuch.Leer,
            new Kauf("alt", Am(2019, 1, 1), "boerse", "BTC", 1m, 4000m), new Kauf("neu", Am(2022, 4, 1), "boerse", "BTC", 1m, 30000m),
            new Transfer("eigen", Am(2022, 5, 1), "boerse", "BTC", 0.5m, "ledger", 0.5m),
            new Transfer("fremd", Am(2022, 6, 1), "boerse", "BTC", 0.5m, "berts_ledger", 0.5m));

        Zuordnen.Pruefe(grundlage, "eigen", [new("alt", 0.5m)], false).Fehler.Should().BeNull();
        Zuordnen.Pruefe(grundlage, "fremd", [new("alt", 0.5m)], false).Fehler.Should().Contain("gesperrt");
    }

    [Fact]
    public void Zuordnung_DieNurBestaetigtAendertNichtsAuchNichtWerDieNetzwerkgebuehrTraegt()
    {
        var entscheidungen = new Entscheidungen { Wallets = [new("boerse", "Anna"), new("alter_ledger", "Anna", Topf.Altbestand)] };
        Vorgang[] vorgaenge =
        [
            new Kauf("alt", Am(2019, 1, 1), "boerse", "BTC", 0.5m, 4000m), new Kauf("neu", Am(2022, 4, 1), "boerse", "BTC", 1m, 30000m),
            new Transfer("t", Am(2022, 5, 1), "boerse", "BTC", 1m, "alter_ledger", 0.99m)
        ];
        var grundlage = new Grundlage(
            entscheidungen, new Uebernahmeergebnis(vorgaenge, [], []), Bestandsrechner.Berechne(entscheidungen.Wallets, vorgaenge), [], false);
        var posten = Zuordnen.Zeige(grundlage, "t")!.Posten.Select(p => new Zuordnung(p.Id, p.Gewaehlt)).ToList();

        var wirkung = Zuordnen.Berechne(grundlage, "t", Zuordnen.Pruefe(grundlage, "t", posten, true).Teile);

        wirkung.Bestand.Should().BeEmpty();
    }

    [Fact]
    public void Entscheide_VerteiltAuchDenHauchDerImBrowserVerlorenGeht()
    {
        var (eintrag, _) = Zuordnen.Entscheide(
            Aus(Zuordnungsbuch.Leer, DreiKaeufeEinVerkauf), "v", [new("neu1", 0.3m), new("neu2", 0.69999999999999m)], false, null, Heute);

        eintrag!.Teile!.Sum(t => t.Menge).Should().Be(1m);
    }

    [Fact]
    public void Klaerung_VerlangtEineBestaetigungWennEinVerkaufAltbestandBrauchte()
    {
        Vorgang[] vorgaenge =
        [
            new Kauf("alt", Am(2019, 1, 1), "boerse", "BTC", 1m, 4000m), new Kauf("neu", Am(2022, 4, 1), "boerse", "BTC", 1m, 30000m),
            new Verkauf("v", Am(2024, 6, 1), "boerse", "BTC", 1.5m, 60000m)
        ];
        var kurse = Kursliste.Leer;

        var offen = Klaerung.Erstelle(Aus(Zuordnungsbuch.Leer, vorgaenge), kurse).Offen;
        var bestaetigt = Klaerung.Erstelle(Aus(Buch("v", new("neu", 1m), new("alt", 0.5m)), vorgaenge), kurse);

        offen.Should().ContainSingle(p => p.Art == KlaerungArt.AltbestandVerwendet && p.Menge == 0.5m && p.Betroffen == 20000m);
        bestaetigt.Offen.Should().BeEmpty();
        bestaetigt.Erledigt.Should().BeEmpty();
    }

    private static readonly Vorgang[] FuerDenPlan =
    [
        new Kauf("alt", Am(2019, 1, 1), "ledger", "BTC", 1m, 4000m),
        new Kauf("neu1", Am(2024, 1, 1), "ledger", "BTC", 0.5m, 20000m),
        new Kauf("neu2", Am(2024, 2, 1), "ledger", "BTC", 0.5m, 30000m)
    ];

    [Fact]
    public void Plan_LaesstDenAltbestandGesperrtUndNenntWasFehlt()
    {
        var (antwort, _) = Planen.Berechne(Aus(Zuordnungsbuch.Leer, FuerDenPlan), new Planauftrag("ledger", "BTC", 1.5m, 60000m), Heute);

        (antwort!.Frei, antwort.Gesperrt, antwort.Fehlmenge).Should().Be((1m, 1m, 0.5m));
        antwort.Teile.Should().OnlyContain(t => t.Topf == Topf.Neubestand);
        (antwort.Erloes, antwort.Kosten, antwort.Gewinn, antwort.Steuer).Should().Be((60000m, 50000m, 10000m, 2750m));
    }

    [Fact]
    public void Plan_LehntEineAuswahlAusDemGesperrtenAltbestandAb()
    {
        var (antwort, fehler) = Planen.Berechne(
            Aus(Zuordnungsbuch.Leer, FuerDenPlan), new Planauftrag("ledger", "BTC", 1m, 60000m, false, [new("alt", 1m)]), Heute);

        antwort.Should().BeNull();
        fehler.Should().Contain("gesperrt");
    }

    [Fact]
    public void Plan_RechnetVerlusteDesselbenJahresGegen()
    {
        var grundlage = Aus(Zuordnungsbuch.Leer,
            [.. FuerDenPlan, new Kauf("e", Am(2025, 1, 1), "boerse", "ETH", 1m, 9000m), new Verkauf("ev", Am(2026, 3, 1), "boerse", "ETH", 1m, 1000m)]);

        var (antwort, _) = Planen.Berechne(grundlage, new Planauftrag("ledger", "BTC", 1m, 60000m), Heute);

        (antwort!.Steuer, antwort.ImJahrBisher, antwort.ZusaetzlicheSteuer).Should().Be((2750m, -8000m, 550m));
    }

    [Fact]
    public void Plan_TeiltDenErloesAufDenCentGenauAuf()
    {
        var kaeufe = Enumerable.Range(1, 3).Select(i => (Vorgang)new Kauf($"k{i}", Am(2024, 1, i), "ledger", "ETH", 1m, 10m)).ToArray();

        var (antwort, _) = Planen.Berechne(Aus(Zuordnungsbuch.Leer, kaeufe), new Planauftrag("ledger", "ETH", 3m, 100.005m), Heute);

        antwort!.Teile.Sum(t => t.Erloes).Should().Be(300.02m);
    }

    [Fact]
    public void Vormerkung_FindetIhreCoinsAuchNachDemTransferZurBoerse()
    {
        var plan = Planen.Merke(Aus(Zuordnungsbuch.Leer, FuerDenPlan), new Planauftrag("ledger", "BTC", 0.5m, 60000m, false, [new("neu2", 0.5m)]), null, Am(2024, 3, 1));
        var buch = Zuordnungsbuch.Leer.Mit(plan.Vormerkung!);
        var grundlage = Aus(buch,
            [.. FuerDenPlan, new Transfer("t", Am(2024, 4, 1), "ledger", "BTC", 1m, "boerse", 0.999m), new Verkauf("v", Am(2024, 4, 2), "boerse", "BTC", 0.5m, 31000m)]);

        Zuordnen.Zeige(grundlage, "t")!.Vorschlag!.Teile.Should().Equal(new Zuordnung("neu2", 0.5m));
        Zuordnen.Zeige(grundlage, "v")!.Vorschlag!.Teile.Single().PostenId.Should().Be("t/neu2");
        Planen.Vormerkungen(grundlage).Single().PassenderVorgang!.Id.Should().Be("v");
    }
}
