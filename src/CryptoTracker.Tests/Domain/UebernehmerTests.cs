using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;
using FluentAssertions;

namespace CryptoTracker.Tests.Domain;

/// <summary>Alle Fälle sind erfunden.</summary>
public class UebernehmerTests
{
    private static readonly Entscheidungen Basis = new()
    {
        Wallets = [new("marktplatz", "Anna"), new("boerse", "Anna"), new("alt", "Anna", Topf.Altbestand), new("extern", "Anna")],
        Ortszeit = ["marktplatz"]
    };

    private static DateTimeOffset Am(int jahr, int monat, int tag, int stunde = 12, int minute = 0)
        => new(jahr, monat, tag, stunde, minute, 0, TimeSpan.Zero);

    private static Uebernahmeergebnis Uebernimm(Entscheidungen e, Handelszeile[] handel, params Transaktionszeile[] transaktionen)
        => new Uebernehmer(e, (_, _) => 2m).Uebernimm(handel, transaktionen);

    [Fact]
    public void Ortszeit_WirdMitSommerUndWinterzeitNachUtcUmgerechnet()
    {
        var u = Uebernimm(Basis,
        [
            new Handelszeile(1, Am(2022, 7, 1), "marktplatz", "EUR", 100m, 1m, "BTC", 1m, 0m),
            new Handelszeile(2, Am(2022, 12, 1), "marktplatz", "EUR", 100m, 1m, "BTC", 1m, 0m)
        ]);

        u.Vorgaenge.Select(v => v.Zeit).Should().Equal(Am(2022, 7, 1, 10), Am(2022, 12, 1, 11));
        u.Vorgaenge.OfType<Kauf>().Should().OnlyContain(k => k.KostenEur == 100m);
    }

    [Fact]
    public void Tausch_VorDemStichtagHatEinenMarktwert()
        => Uebernimm(Basis, [new Handelszeile(1, Am(2018, 1, 1), "boerse", "BTC", 0.5m, 0m, "XYZ", 100m, 0m)])
            .Vorgaenge.OfType<Tausch>().Single().MarktwertEur.Should().Be(1m);

    [Fact]
    public void Tausch_RechnetGebuehrenJeNachWaehrung()
    {
        var u = Uebernimm(Basis, [new Handelszeile(1, Am(2024, 1, 1), "boerse", "BNB", 10m, 0.1m, "ETH", 2m, 0.02m, "XYZ", 0.5m)]);

        u.Vorgaenge.OfType<Tausch>().Single().Should().BeEquivalentTo(new { Menge = 10.1m, NachMenge = 1.98m, MarktwertEur = 3.96m });
        u.Vorgaenge.OfType<Abgang>().Single().Should().BeEquivalentTo(new { Symbol = "XYZ", Menge = 0.5m, Art = AbgangArt.Gebuehr });
    }

    [Fact]
    public void Transfer_UeberTransactionIdGiltAuchNachLangerZeit()
    {
        var u = Uebernimm(Basis, [],
            new Transaktionszeile(1, Am(2024, 1, 1), "boerse", false, "BTC", 1.01m, 0.01m, "tx"),
            new Transaktionszeile(2, Am(2024, 1, 3), "extern", true, "BTC", 1m, 0m, "tx"));

        u.Verknuepfungen.Should().ContainSingle().Which.Durch.Should().Be(VerknuepftDurch.TransactionId);
        u.Vorgaenge.Should().ContainSingle().Which.Should().BeOfType<Transfer>();
    }

    [Fact]
    public void Transfer_GleichHoheAmSelbenTagTrenntDieUhrzeit()
    {
        var u = Uebernimm(Basis, [],
            new Transaktionszeile(1, Am(2024, 1, 1, 21, 10), "boerse", false, "BTC", 1.01m, 0.01m),
            new Transaktionszeile(2, Am(2024, 1, 1, 21, 50), "boerse", false, "BTC", 1.01m, 0.01m),
            new Transaktionszeile(3, Am(2024, 1, 1, 21, 51), "alt", true, "BTC", 0.99m, 0m),
            new Transaktionszeile(4, Am(2024, 1, 1, 21, 11), "extern", true, "BTC", 0.99m, 0m));

        u.Verknuepfungen.Select(v => (v.AbgangId, v.ZugangId)).Should().BeEquivalentTo([(1, 4), (2, 3)]);
    }

    [Fact]
    public void Transfer_WirdNichtGeratenWennMengeOderZeitNichtPassen()
    {
        var u = Uebernimm(Basis, [],
            new Transaktionszeile(1, Am(2024, 1, 1), "boerse", false, "BTC", 1.01m, 0.01m),
            new Transaktionszeile(2, Am(2024, 1, 1), "extern", true, "BTC", 0.9m, 0m),
            new Transaktionszeile(3, Am(2024, 1, 2), "alt", true, "BTC", 1m, 0m));

        u.Verknuepfungen.Should().BeEmpty();
        u.Klaerfaelle.Should().HaveCount(3);
    }

    [Fact]
    public void Fehltausch_VerschwindetBisAufDieVerloreneMenge()
    {
        var e = Basis with { Fehltausch = new Dictionary<string, string> { ["ETH"] = "BETH" } };

        var u = Uebernimm(e,
        [
            new Handelszeile(1, Am(2021, 11, 10), "boerse", "ETH", 9m, 0m, "BETH", 10m, 0m),
            new Handelszeile(2, Am(2021, 11, 12), "boerse", "BETH", 10m, 0m, "ETH", 8.9m, 0.1m)
        ]);

        u.Vorgaenge.Should().ContainSingle().Which.Should().BeOfType<Abgang>()
            .Which.Should().BeEquivalentTo(new { Symbol = "ETH", Menge = 0.2m, Art = AbgangArt.Schwund });
    }

    [Fact]
    public void Umstellung_DesselbenCoinsBleibtAltbestand()
    {
        var e = Basis with { Umstellungen = [new(2, 3, true)], Regeln = [new("Airdrop", true, Einstufung.OhneKosten)] };
        var u = Uebernimm(e, [],
            new Transaktionszeile(1, Am(2019, 1, 1), "boerse", true, "ABC", 5m, 0m, Kommentar: "Airdrop Assets"),
            new Transaktionszeile(2, Am(2022, 1, 24), "boerse", false, "ABC", 5m, 0m),
            new Transaktionszeile(3, Am(2022, 1, 25), "boerse", true, "ABCD", 5000m, 0m));

        var ergebnis = Bestandsrechner.Berechne(e.Wallets, u.Vorgaenge);

        ergebnis.Bestand.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Symbol = "ABCD", Menge = 5000m, Topf = Topf.Altbestand });
        ergebnis.Realisierungen.Should().BeEmpty();
        ergebnis.Hinweise.Should().BeEmpty();
    }

    [Fact]
    public void Regel_StuftNachDemKommentarEinUndDieEinzelentscheidungGehtVor()
    {
        var e = Basis with
        {
            Regeln = [new("Einkauf", false, Einstufung.Zahlung)],
            Einstufungen = new Dictionary<int, Einstufung> { [2] = Einstufung.Geschenk }
        };
        var u = Uebernimm(e, [],
            new Transaktionszeile(1, Am(2024, 1, 1), "boerse", false, "LTC", 1.1m, 0.1m, Kommentar: "Einkauf Buch"),
            new Transaktionszeile(2, Am(2024, 1, 2), "boerse", false, "LTC", 1m, 0m, Kommentar: "Einkauf Geschenk"));

        u.Vorgaenge.OfType<Verkauf>().Single().Should().BeEquivalentTo(new { Zahlung = true, Menge = 1.1m, ErloesEur = 2m });
        u.Vorgaenge.OfType<Abgang>().Single().Art.Should().Be(AbgangArt.Geschenk);
    }

    [Fact]
    public void DoppeltAbgezogeneGebuehr_WirdAusDemAbgangKorrigiert()
    {
        var e = Basis with { GebuehrDoppelt = ["alt"] };

        var u = Uebernimm(e, [],
            new Transaktionszeile(1, Am(2024, 1, 1), "boerse", false, "BTC", 1.01m, 0.01m),
            new Transaktionszeile(2, Am(2024, 1, 1), "alt", true, "BTC", 0.99m, 0m));

        u.Vorgaenge.OfType<Transfer>().Single().NachMenge.Should().Be(1m);
    }

    [Fact]
    public void Treuhand_StehtInDerUebergabe()
    {
        var e = Basis with { Wallets = [new("boerse", "Anna"), new("tresor", "Berta")], Treuhand = [1] };
        var u = Uebernimm(e, [new Handelszeile(9, Am(2019, 1, 1), "boerse", "EUR", 100m, 0m, "BTC", 2m, 0m)],
            new Transaktionszeile(1, Am(2024, 1, 1), "boerse", false, "BTC", 1.01m, 0.01m),
            new Transaktionszeile(2, Am(2024, 1, 1), "tresor", true, "BTC", 1m, 0m));

        Bestandsrechner.Berechne(e.Wallets, u.Vorgaenge).Uebergaben.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new { AnPerson = "Berta", Menge = 1m, Treuhand = true });
    }
}
