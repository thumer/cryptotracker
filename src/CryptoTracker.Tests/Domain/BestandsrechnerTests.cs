using CryptoTracker.Domain;
using FluentAssertions;

namespace CryptoTracker.Tests.Domain;

/// <summary>Alle Fälle sind erfunden.</summary>
public class BestandsrechnerTests
{
    private static readonly Wallet Boerse = new("boerse", "Anna");
    private static readonly Wallet Tresor = new("tresor", "Anna");
    private static readonly Wallet AltTresor = new("alt-tresor", "Anna", Topf.Altbestand);
    private static readonly Wallet BertasTresor = new("berta", "Berta");
    private static readonly Wallet[] Wallets = [Boerse, Tresor, AltTresor, BertasTresor];

    private static DateTimeOffset Am(int jahr, int monat, int tag) => new(jahr, monat, tag, 12, 0, 0, TimeSpan.Zero);

    private static Ergebnis Rechne(params Vorgang[] vorgaenge) => Bestandsrechner.Berechne(Wallets, vorgaenge);

    [Theory]
    [InlineData("2021-02-28T22:59:59Z", Topf.Altbestand)]
    [InlineData("2021-02-28T23:00:00Z", Topf.Neubestand)] // In Wien ist schon der 1. März.
    public void Topf_StichtagZaehltInOesterreichischerZeit(string zeit, Topf erwartet)
        => Steuerregeln.TopfFuer(DateTimeOffset.Parse(zeit)).Should().Be(erwartet);

    [Fact]
    public void Verkauf_NimmtStandardmaessigDenNeubestand()
    {
        var e = Rechne(
            new Kauf("alt", Am(2019, 5, 1), "boerse", "BTC", 1m, 5000m),
            new Kauf("neu", Am(2024, 5, 1), "boerse", "BTC", 1m, 30000m),
            new Verkauf("v", Am(2025, 5, 1), "boerse", "BTC", 0.5m, 20000m));

        var r = e.Realisierungen.Should().ContainSingle().Subject;
        r.Topf.Should().Be(Topf.Neubestand);
        r.Behandlung.Should().Be(Behandlung.Kryptoeinkunft);
        r.Gewinn.Should().Be(5000m);
        e.Bestand.Single(p => p.Id == "alt").Menge.Should().Be(1m);
        e.Hinweise.Should().BeEmpty();
    }

    [Fact]
    public void Verkauf_MeldetWennDieStandardregelAltbestandBraucht()
    {
        var e = Rechne(
            new Kauf("alt", Am(2019, 5, 1), "boerse", "BTC", 1m, 5000m),
            new Kauf("neu", Am(2024, 5, 1), "boerse", "BTC", 1m, 30000m),
            new Verkauf("v", Am(2025, 5, 1), "boerse", "BTC", 1.25m, 50000m));

        e.Hinweise.Should().ContainSingle(h => h.Code == HinweisCode.AltbestandVerwendet && h.Menge == 0.25m);
        e.Realisierungen.Single(r => r.Topf == Topf.Altbestand).Behandlung.Should().Be(Behandlung.Steuerfrei);
    }

    [Fact]
    public void Verkauf_FolgtDerZuordnungDerPerson()
    {
        var zuordnung = new Dictionary<string, IReadOnlyList<Zuordnung>> { ["v"] = [new("alt", 0.5m)] };

        var e = Bestandsrechner.Berechne(Wallets,
        [
            new Kauf("alt", Am(2019, 5, 1), "boerse", "BTC", 1m, 5000m),
            new Kauf("neu", Am(2024, 5, 1), "boerse", "BTC", 1m, 30000m),
            new Verkauf("v", Am(2025, 5, 1), "boerse", "BTC", 0.5m, 20000m)
        ], zuordnung);

        e.Realisierungen.Should().ContainSingle().Which.PostenId.Should().Be("alt");
        e.Hinweise.Should().BeEmpty();
    }

    [Fact]
    public void Zuordnung_DieNichtMehrPasstWirdGemeldetUndErgaenzt()
    {
        var zuordnung = new Dictionary<string, IReadOnlyList<Zuordnung>> { ["v"] = [new("gibt-es-nicht", 0.5m)] };

        var e = Bestandsrechner.Berechne(Wallets,
        [
            new Kauf("neu", Am(2024, 5, 1), "boerse", "BTC", 1m, 30000m),
            new Verkauf("v", Am(2025, 5, 1), "boerse", "BTC", 0.5m, 20000m)
        ], zuordnung);

        e.Hinweise.Should().ContainSingle(h => h.Code == HinweisCode.ZuordnungPasstNicht);
        e.Realisierungen.Should().ContainSingle().Which.PostenId.Should().Be("neu");
    }

    [Fact]
    public void Verkauf_Ab2023ZaehltDerDurchschnittspreisDesNeubestands()
    {
        var e = Rechne(
            new Kauf("alt", Am(2019, 5, 1), "boerse", "ETH", 1m, 100m),
            new Kauf("a", Am(2022, 5, 1), "boerse", "ETH", 1m, 1000m),
            new Kauf("b", Am(2023, 5, 1), "boerse", "ETH", 3m, 6000m),
            new Verkauf("v", Am(2024, 5, 1), "boerse", "ETH", 1m, 3000m));

        e.Realisierungen.Single().Anschaffungskosten.Should().Be(1750m);
        e.Bestand.Single(p => p.Id == "b").Anschaffungskosten.Should().Be(5250m);
        e.Bestand.Single(p => p.Id == "alt").Anschaffungskosten.Should().Be(100m);
    }

    [Fact]
    public void Durchschnittspreis_GiltJeWallet()
    {
        var e = Rechne(
            new Kauf("a", Am(2023, 5, 1), "boerse", "ETH", 1m, 1000m),
            new Kauf("b", Am(2023, 6, 1), "tresor", "ETH", 1m, 3000m),
            new Verkauf("v", Am(2024, 5, 1), "tresor", "ETH", 1m, 3000m));

        e.Realisierungen.Single().Gewinn.Should().Be(0m);
    }

    [Fact]
    public void Tausch_ImNeubestandIstSteuerneutralUndFuehrtKostenWeiter()
    {
        var e = Rechne(
            new Kauf("k", Am(2024, 1, 1), "boerse", "ETH", 2m, 4000m),
            new Tausch("t", Am(2024, 6, 1), "boerse", "ETH", 1m, "BTC", 0.05m, null));

        e.Realisierungen.Should().BeEmpty();
        e.Hinweise.Should().BeEmpty();
        var btc = e.Bestand.Single(p => p.Symbol == "BTC");
        btc.Should().BeEquivalentTo(new { Topf = Topf.Neubestand, Anschaffungskosten = 2000m, Einstand = 2000m, VorgaengerId = "k" });
    }

    [Fact]
    public void Tausch_VonAltbestandErgibtNeubestandZumMarktwertUndBehaeltDieHerkunft()
    {
        var e = Rechne(
            new Kauf("k", Am(2018, 1, 1), "boerse", "BTC", 1m, 8000m),
            new Tausch("t", Am(2024, 6, 1), "boerse", "BTC", 1m, "ETH", 18m, 60000m));

        var eth = e.Bestand.Single();
        eth.Topf.Should().Be(Topf.Neubestand);
        eth.Anschaffungskosten.Should().Be(60000m);
        eth.Einstand.Should().Be(8000m);
        e.Realisierungen.Single().Behandlung.Should().Be(Behandlung.Steuerfrei);
        e.Hinweise.Should().ContainSingle(h => h.Code == HinweisCode.AltbestandVerwendet);
    }

    [Fact]
    public void Tausch_VonAltbestandOhneKursWirdGemeldet()
    {
        var e = Rechne(
            new Kauf("k", Am(2018, 1, 1), "boerse", "BTC", 1m, 8000m),
            new Tausch("t", Am(2024, 6, 1), "boerse", "BTC", 1m, "ETH", 18m, null));

        e.Bestand.Single().Anschaffungskosten.Should().BeNull();
        e.Hinweise.Should().Contain(h => h.Code == HinweisCode.KursFehlt);
    }

    [Fact]
    public void Tausch_VorDemStichtagBleibtAltbestand()
    {
        var e = Rechne(
            new Kauf("k", Am(2018, 9, 1), "boerse", "ETH", 10m, 2000m),
            new Tausch("t", Am(2018, 12, 1), "boerse", "ETH", 10m, "BTC", 0.3m, null));

        e.Bestand.Single().Should().BeEquivalentTo(new { Symbol = "BTC", Topf = Topf.Altbestand, Einstand = 2000m });
        e.Hinweise.Should().BeEmpty();
    }

    [Fact]
    public void Transfer_BehaeltDatumUndKostenUndVerliertNurDieGebuehr()
    {
        var e = Rechne(
            new Kauf("k", Am(2019, 1, 1), "boerse", "ETH", 10m, 1000m),
            new Transfer("t", Am(2022, 6, 1), "boerse", "ETH", 10m, "tresor", 9.9m));

        var p = e.Bestand.Single();
        p.Should().BeEquivalentTo(new { Wallet = "tresor", Menge = 9.9m, Topf = Topf.Altbestand, Angeschafft = Am(2019, 1, 1), Anschaffungskosten = 990m });
        e.Uebergaben.Should().BeEmpty();
    }

    [Fact]
    public void Transfer_InsWalletFuerAltbestandNimmtZuerstAltbestand()
    {
        var e = Rechne(
            new Kauf("alt", Am(2019, 1, 1), "boerse", "ETH", 5m, 1000m),
            new Kauf("neu", Am(2022, 1, 1), "boerse", "ETH", 5m, 9000m),
            new Transfer("t", Am(2022, 6, 1), "boerse", "ETH", 5m, "alt-tresor", 5m));

        e.Bestand.Single(p => p.Wallet == "alt-tresor").Topf.Should().Be(Topf.Altbestand);
        e.Bestand.Single(p => p.Wallet == "boerse").Topf.Should().Be(Topf.Neubestand);
    }

    [Fact]
    public void Netzwerkgebuehr_WirdAusDemAnderenTopfGenommenDamitDasZielSortenreinBleibt()
    {
        var e = Rechne(
            new Kauf("alt", Am(2019, 1, 1), "boerse", "BTC", 1m, 4000m),
            new Kauf("neu", Am(2022, 11, 1), "boerse", "BTC", 1m, 16000m),
            new Transfer("t", Am(2022, 12, 1), "boerse", "BTC", 1.1m, "alt-tresor", 1m));

        e.Bestand.Single(p => p.Wallet == "alt-tresor").Should().BeEquivalentTo(new { Topf = Topf.Altbestand, Menge = 1m, Anschaffungskosten = 4000m });
        e.Bestand.Single(p => p.Wallet == "boerse").Menge.Should().Be(0.9m);
    }

    [Fact]
    public void Transfer_AnAnderePersonIstEineUebergabeOhneRealisierung()
    {
        var e = Rechne(
            new Kauf("k", Am(2019, 1, 1), "boerse", "BTC", 1m, 4000m),
            new Transfer("t", Am(2023, 6, 1), "boerse", "BTC", 0.5m, "berta", 0.5m));

        e.Realisierungen.Should().BeEmpty();
        e.Uebergaben.Should().ContainSingle().Which.Should().BeEquivalentTo(new { VonPerson = "Anna", AnPerson = "Berta", Menge = 0.5m, Topf = Topf.Altbestand });
        e.Bestand.Single(p => p.Wallet == "berta").Angeschafft.Should().Be(Am(2019, 1, 1));
    }

    [Fact]
    public void Schwund_LaesstTopfKostenUndHerkunftUnveraendert()
    {
        var e = Rechne(
            new Kauf("k", Am(2019, 1, 1), "boerse", "ETH", 10m, 1000m),
            new Abgang("s", Am(2021, 11, 1), "boerse", "ETH", 0.1m, AbgangArt.Schwund));

        e.Bestand.Single().Should().BeEquivalentTo(new { Id = "k", Menge = 9.9m, Topf = Topf.Altbestand, Anschaffungskosten = 1000m, Einstand = 1000m });
    }

    [Fact]
    public void Airdrop_HatKeineKostenUndDerVerkaufIstVollSteuerpflichtig()
    {
        var e = Rechne(
            new Zugang("z", Am(2022, 9, 1), "boerse", "XYZ", 10m, ZugangArt.OhneKosten),
            new Verkauf("v", Am(2024, 1, 1), "boerse", "XYZ", 10m, 55.5m));

        e.Realisierungen.Single().Gewinn.Should().Be(55.5m);
    }

    [Fact]
    public void Bestand_ReichtNicht_FehlendesGiltAlsNeubestandOhneKosten()
    {
        var e = Rechne(
            new Kauf("k", Am(2024, 1, 1), "boerse", "BTC", 1m, 30000m),
            new Verkauf("v", Am(2024, 6, 1), "boerse", "BTC", 1.5m, 60000m));

        e.Hinweise.Should().ContainSingle(h => h.Code == HinweisCode.BestandReichtNicht && h.Menge == 0.5m);
        e.Realisierungen.Sum(r => r.Gewinn).Should().Be(30000m);
    }

    [Fact]
    public void Erloes_VerteiltSichAufDenCentGenau()
    {
        var e = Rechne(
            new Kauf("a", Am(2024, 1, 1), "boerse", "BTC", 1m, 10m),
            new Kauf("b", Am(2024, 1, 2), "boerse", "BTC", 1m, 10m),
            new Kauf("c", Am(2024, 1, 3), "boerse", "BTC", 1m, 10m),
            new Verkauf("v", Am(2024, 6, 1), "boerse", "BTC", 3m, 100m));

        e.Realisierungen.Select(r => r.Erloes).Should().Equal(33.33m, 33.33m, 33.34m);
    }

    [Fact]
    public void Weg_FuehrtVomEuroUeberDenTauschBisZumLetztenWallet()
    {
        var e = Rechne(
            new Kauf("k", Am(2018, 9, 1), "boerse", "ETH", 10m, 2000m),
            new Tausch("t", Am(2018, 12, 1), "boerse", "ETH", 10m, "BTC", 0.3m, null),
            new Transfer("x", Am(2022, 12, 1), "boerse", "BTC", 0.3m, "tresor", 0.3m));

        var weg = new List<string>();
        for (var id = e.Bestand.Single().Id; id is not null; id = e.Bewegungen.Single(b => b.NachPostenId == id).VonPostenId)
            weg.Add(e.Bewegungen.Single(b => b.NachPostenId == id).VorgangId);
        weg.Should().Equal("x", "t", "k");
    }
}
