using CryptoTracker.Application;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;
using CryptoTracker.Infrastructure;
using FluentAssertions;

namespace CryptoTracker.Tests.Application;

/// <summary>Alle Fälle sind erfunden.</summary>
public class AuskunftTests
{
    private static readonly DateOnly Heute = new(2026, 12, 30);

    private static DateTimeOffset Am(int jahr, int monat, int tag) => new(jahr, monat, tag, 12, 0, 0, TimeSpan.Zero);

    private static Grundlage Aus(params Vorgang[] vorgaenge)
    {
        var entscheidungen = new Entscheidungen
        {
            Wallets = [new("boerse", "Anna"), new("ledger", "Anna"), new("berts_ledger", "Bert")],
            Walletnamen = new Dictionary<string, string> { ["ledger"] = "Mein Ledger" }
        };
        return new Grundlage(entscheidungen, new Uebernahmeergebnis(vorgaenge, [], []), Bestandsrechner.Berechne(entscheidungen.Wallets, vorgaenge), [], false);
    }

    private static Kursliste Kurse(params (string Symbol, decimal Kurs)[] kurse)
        => new(Am(2026, 12, 30), kurse.ToDictionary(k => k.Symbol, k => k.Kurs));

    private static readonly Vorgang[] ZweiKaeufeEinUmweg =
    [
        new Kauf("btc", Am(2024, 1, 1), "boerse", "BTC", 0.1m, 4000m),
        new Tausch("tausch", Am(2024, 2, 1), "boerse", "BTC", 0.1m, "ETH", 2m, null),
        new Kauf("eth", Am(2024, 3, 1), "boerse", "ETH", 1m, 3000m),
        new Transfer("transfer", Am(2024, 4, 1), "boerse", "ETH", 3m, "ledger", 3m)
    ];

    [Fact]
    public void Faden_FuehrtJedenKaufUngeteiltBisZumZielUndBehaeltDenEinstand()
    {
        var weg = Weg.ZumBestand(Aus(ZweiKaeufeEinUmweg).Ergebnis, "ledger", "ETH");

        weg.Faeden.Select(f => (f.Schritte.Count, f.Einstand)).Should().BeEquivalentTo([(3, 4000m), (2, 3000m)]);
        weg.Faeden.Sum(f => f.Einstand).Should().Be(weg.Ursprung.Sum(b => b.Einstand));
    }

    [Fact]
    public void Flussbild_EndetHeuteUndStelltJedenVorgaengerWeiterLinks()
    {
        var antwort = Herkunftsauskunft.ZumBestand(Aus(ZweiKaeufeEinUmweg), Kursliste.Leer, "ledger", "ETH", null, Heute)!;

        var spalte = antwort.Bild.Stationen.ToDictionary(s => s.Id, s => s.Spalte);
        antwort.Bild.Faeden.Should().OnlyContain(f => f.Schritte.Zip(f.Schritte.Skip(1)).All(p => spalte[p.First.StationId] < spalte[p.Second.StationId]));
        antwort.Bild.Stationen.Where(s => s.Art == StationArt.Heute).Should().ContainSingle()
            .Which.Should().Match<Station>(s => s.Menge == 3m && s.Einstand == 7000m && s.Walletname == "Mein Ledger");
        antwort.Saetze.Should().Equal("Alles begann mit 2 Käufen zwischen 01.01.2024 und 01.03.2024.", "Ein Teil des Geldes steckte vorher in BTC.");
    }

    [Fact]
    public void Flussbild_FasstVieleGleichartigeKaeufeZusammenOhneEinenZuVerlieren()
    {
        var kaeufe = Enumerable.Range(1, 20).Select(i => (Vorgang)new Kauf($"k{i}", Am(2024, 1 + i % 10, i), "boerse", "ETH", 1m, 100m)).ToArray();

        var bild = Herkunftsauskunft.ZumBestand(Aus(kaeufe), Kursliste.Leer, "boerse", "ETH", null, Heute)!.Bild;

        var anfang = bild.Stationen.Where(s => s.Spalte == 0).ToList();
        anfang.Should().HaveCountLessThanOrEqualTo(6);
        anfang.SelectMany(s => s.Vorgaenge).Should().BeEquivalentTo(kaeufe.Select(k => k.Id));
        anfang.Sum(s => s.Einstand).Should().Be(2000m);
        bild.Faeden.Should().HaveCount(20);
    }

    [Fact]
    public void Flussbild_EinesVerkaufsZeigtNurDieVerkauftenCoins()
    {
        var antwort = Herkunftsauskunft.ZumVorgang(Aus([.. ZweiKaeufeEinUmweg, new Verkauf("v", Am(2024, 5, 1), "ledger", "ETH", 2m, 6000m)]), "v")!;

        antwort.Bild.Stationen.Single(s => s.Art == StationArt.Verkauf).Menge.Should().Be(2m);
        antwort.Teile.Sum(t => t.Menge).Should().Be(2m);
        antwort.Teile.Sum(t => t.Erloes).Should().Be(6000m);
        antwort.Teile.Should().OnlyContain(t => t.Behandlung == Behandlung.Kryptoeinkunft);
    }

    [Fact]
    public void Flussbild_NenntDieUebergabeAnEineAnderePerson()
    {
        var bild = Herkunftsauskunft.ZumBestand(
            Aus(new Kauf("k", Am(2020, 1, 1), "boerse", "BTC", 1m, 5000m), new Transfer("t", Am(2022, 1, 1), "boerse", "BTC", 1m, "berts_ledger", 1m)),
            Kursliste.Leer, "berts_ledger", "BTC", null, Heute)!.Bild;

        bild.Stationen.Select(s => (s.Art, s.Person)).Should().Equal((StationArt.Kauf, "Anna"), (StationArt.Uebergabe, "Bert"), (StationArt.Heute, "Bert"));
    }

    [Fact]
    public void Flussbild_BildetAuchEinenAbgangOhneBestandAb()
    {
        var antwort = Herkunftsauskunft.ZumVorgang(Aus(new Tausch("t", Am(2018, 1, 1), "boerse", "ETH", 1m, "BTC", 0.1m, null)), "t")!;

        antwort.Bild.Stationen.Select(s => s.Art).Should().Equal(StationArt.Unbelegt, StationArt.Tausch);
        antwort.Saetze.Should().Contain("Bei einem Anfang fehlt der Beleg.");
    }

    [Fact]
    public void Bestand_TrenntDieToepfeUndRechnetSteuerNurAufDenNeubestand()
    {
        var antwort = Bestandsauskunft.Erstelle(Aus(
            new Kauf("alt", Am(2020, 1, 1), "ledger", "ETH", 1m, 200m),
            new Kauf("neu", Am(2023, 1, 1), "ledger", "ETH", 1m, 1000m)), Kurse(("ETH", 2000m)));

        var anna = antwort.Personen.Single();
        (anna.Altbestand.Wert, anna.Altbestand.Steuer).Should().Be((2000m, 0m));
        (anna.Neubestand.Wert, anna.Neubestand.Steuer).Should().Be((2000m, 275m));
        anna.Coins.Single().Plaetze.Should().HaveCount(2);
    }

    [Fact]
    public void Bestand_RechnetVerlusteEinesCoinsGegenGewinneEinesAnderen()
    {
        var antwort = Bestandsauskunft.Erstelle(Aus(
            new Kauf("a", Am(2023, 1, 1), "ledger", "ETH", 1m, 1000m),
            new Kauf("b", Am(2023, 1, 1), "ledger", "BTC", 1m, 1000m)), Kurse(("ETH", 1400m), ("BTC", 900m)));

        antwort.Personen.Single().Neubestand.Steuer.Should().Be(82.5m);
    }

    [Fact]
    public void Bestand_NenntCoinsOhneKursStattSieMitNullZuBewerten()
    {
        var antwort = Bestandsauskunft.Erstelle(Aus(new Kauf("a", Am(2023, 1, 1), "ledger", "XYZ", 1m, 1000m)), Kurse(("ETH", 1400m)));

        antwort.Personen.Single().Neubestand.OhneKurs.Should().Equal("XYZ");
        antwort.Personen.Single().Coins.Single().Wert.Should().BeNull();
    }

    [Fact]
    public void Klaerung_TrenntWasNochWirktVonDemWasKeineFolgenHat()
    {
        var antwort = Klaerung.Erstelle(Aus(
            new Zugang("da", Am(2023, 1, 1), "ledger", "ETH", 1m, ZugangArt.Unbelegt),
            new Zugang("weg", Am(2019, 1, 1), "boerse", "ADA", 1m, ZugangArt.Unbelegt),
            new Abgang("weg2", Am(2022, 1, 1), "boerse", "ADA", 1m, AbgangArt.Verloren),
            new Zugang("klein", Am(2024, 1, 1), "ledger", "BTC", 0.00001m, ZugangArt.Unbelegt),
            new Zugang("ohnekurs", Am(2024, 2, 1), "ledger", "XYZ", 1m, ZugangArt.Unbelegt)), Kurse(("ETH", 1500m), ("BTC", 45000m)));

        antwort.Offen.Select(p => (p.VorgangId, p.Betroffen)).Should().Equal(("ohnekurs", null), ("da", 1500m));
        antwort.Erledigt.Select(p => p.VorgangId).Should().Equal("klein", "weg");
    }

    [Fact]
    public void Klaerung_RechnetBelegteCoinsDesselbenTransfersNichtMit()
    {
        var antwort = Klaerung.Erstelle(Aus(
            new Kauf("k", Am(2024, 1, 1), "boerse", "ETH", 1m, 2000m),
            new Transfer("t", Am(2024, 2, 1), "boerse", "ETH", 1.001m, "ledger", 1.001m)), Kurse(("ETH", 1500m)));

        antwort.Offen.Should().BeEmpty();
        antwort.Erledigt.Single().Betroffen.Should().Be(1.5m);
    }

    [Fact]
    public void Kurse_KommenDirektInEuroOderUeberDenDollar()
    {
        var euro = Binancekurse.InEuro(new Dictionary<string, decimal> { ["EURUSDT"] = 1.25m, ["BTCEUR"] = 40000m, ["BTCUSDT"] = 51000m, ["FETUSDT"] = 0.5m });

        euro.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["BTC"] = 40000m, ["FET"] = 0.4m, ["USDT"] = 0.8m });
    }

    [Fact]
    public async Task Beispieldaten_LassenSichInJederAnsichtDarstellen()
    {
        var beispiel = new Beispieldaten();
        var grundlage = beispiel.Lade();
        var kurse = await beispiel.LadeAsync(default);

        foreach (var zeile in Vorgangsliste.Erstelle(grundlage))
            Herkunftsauskunft.ZumVorgang(grundlage, zeile.Id).Should().NotBeNull();
        foreach (var platz in Bestandsauskunft.Erstelle(grundlage, kurse).Personen.SelectMany(p => p.Coins.SelectMany(c => c.Plaetze.Select(x => (c.Symbol, x)))))
        {
            var weg = Herkunftsauskunft.ZumBestand(grundlage, kurse, platz.x.Wallet, platz.Symbol, platz.x.Topf, Heute)!;
            weg.Menge.Should().Be(platz.x.Menge);
            weg.Bild.Faeden.Sum(f => f.Einstand).Should().BeApproximately(platz.x.Einstand, 0.05m);
        }

        Klaerung.Erstelle(grundlage, kurse).Offen.Should().NotBeEmpty();
    }
}
