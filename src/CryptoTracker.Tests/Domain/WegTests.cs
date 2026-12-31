using CryptoTracker.Application;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;
using FluentAssertions;

namespace CryptoTracker.Tests.Domain;

/// <summary>Alle Fälle sind erfunden.</summary>
public class WegTests
{
    private static readonly Wallet[] Wallets = [new("boerse", "Anna"), new("ledger", "Anna"), new("bitcoin.de", "Anna")];

    private static DateTimeOffset Am(int jahr, int monat, int tag) => new(jahr, monat, tag, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Bestand_ZeigtBeideKaeufeUndDenUmwegUeberBitcoin()
    {
        var e = Bestandsrechner.Berechne(Wallets,
        [
            new Kauf("btc", Am(2024, 1, 1), "boerse", "BTC", 0.1m, 4000m),
            new Tausch("tausch", Am(2024, 2, 1), "boerse", "BTC", 0.1m, "ETH", 2m, null),
            new Kauf("eth", Am(2024, 3, 1), "boerse", "ETH", 1m, 3000m),
            new Transfer("transfer", Am(2024, 4, 1), "boerse", "ETH", 3m, "ledger", 3m)
        ]);

        var weg = Weg.ZumBestand(e, "ledger", "ETH");

        weg.Ursprung.Select(b => (b.VorgangId, b.Symbol, b.Menge, b.Einstand))
            .Should().Equal(("btc", "BTC", 0.1m, 4000m), ("eth", "ETH", 1m, 3000m));
        weg.Fluesse.Select(f => f.Art).Should().BeEquivalentTo([BewegungArt.Tausch, BewegungArt.Transfer, BewegungArt.Transfer]);
        weg.Enden.Should().BeEmpty();
    }

    [Fact]
    public void Verkauf_ZeigtNurDenAnteilDerVerkauftenCoins()
    {
        var e = Bestandsrechner.Berechne(Wallets,
        [
            new Kauf("k", Am(2024, 1, 1), "boerse", "ETH", 10m, 20000m),
            new Transfer("t1", Am(2024, 2, 1), "boerse", "ETH", 8m, "ledger", 8m),
            new Transfer("t2", Am(2024, 3, 1), "ledger", "ETH", 4m, "bitcoin.de", 4m),
            new Verkauf("v", Am(2024, 4, 1), "bitcoin.de", "ETH", 1m, 3000m)
        ]);

        var weg = Weg.ZumVorgang(e, "v");

        weg.Bloecke.Select(b => (b.Wallet, b.Menge)).Should().Equal(("boerse", 1m), ("ledger", 1m), ("bitcoin.de", 1m));
        weg.Ursprung.Single().Einstand.Should().Be(2000m);
        weg.Enden.Should().ContainSingle().Which.Art.Should().Be(BewegungArt.Verkauf);
    }

    [Fact]
    public void Verkauf_AusZweiTransfersDesselbenKaufsFuehrtDenKaufEinmalMitDerSumme()
    {
        var e = Bestandsrechner.Berechne(Wallets,
        [
            new Kauf("k", Am(2024, 1, 1), "boerse", "ETH", 10m, 20000m),
            new Transfer("t1", Am(2024, 2, 1), "boerse", "ETH", 1m, "ledger", 1m),
            new Transfer("t2", Am(2024, 3, 1), "boerse", "ETH", 2m, "ledger", 2m),
            new Verkauf("v", Am(2024, 4, 1), "ledger", "ETH", 3m, 9000m)
        ]);

        Weg.ZumVorgang(e, "v").Ursprung.Should().ContainSingle().Which.Menge.Should().Be(3m);
    }

    [Fact]
    public void DurchVorgang_LaeuftBisHeuteUndBisZuJedemEndeWeiter()
    {
        var e = Bestandsrechner.Berechne(Wallets,
        [
            new Kauf("k", Am(2024, 1, 1), "boerse", "ETH", 10m, 20000m),
            new Transfer("t1", Am(2024, 2, 1), "boerse", "ETH", 8m, "ledger", 8m),
            new Transfer("t2", Am(2024, 3, 1), "ledger", "ETH", 4m, "bitcoin.de", 4m),
            new Verkauf("v1", Am(2024, 4, 1), "bitcoin.de", "ETH", 1m, 3000m),
            new Verkauf("v2", Am(2024, 5, 1), "bitcoin.de", "ETH", 1m, 3000m),
            new Abgang("weg", Am(2024, 6, 1), "ledger", "ETH", 3m, AbgangArt.Verloren)
        ]);

        // Acht Coins gingen mit t1: zwei verkauft, drei verloren, drei noch da. Was auf der Börse blieb, gehört nicht dazu.
        var weg = Weg.DurchVorgang(e, "t1");
        weg.Faeden.Select(f => (f.Ende?.VorgangId, f.Schritte.Count, f.Schritte[^1].Menge)).Should()
            .BeEquivalentTo([("v1", 3, 1m), ("v2", 3, 1m), ("weg", 2, 3m), ((string?)null, 3, 2m), (null, 2, 1m)]);
        weg.Ursprung.Single().Menge.Should().Be(8m);
        weg.Faeden.Sum(f => f.Einstand).Should().Be(16000m);

        // Jedes Ende bekommt seinen Kasten, auch zwei Verkäufe aus demselben Posten.
        var bild = Flussbild.Erstelle(weg, new Walletnamen(new Entscheidungen { Wallets = Wallets }), new DateOnly(2024, 7, 1));
        bild.Stationen.Where(s => s.Art is StationArt.Verkauf or StationArt.Abgang or StationArt.Heute).Select(s => (s.Art, s.Menge)).Should()
            .BeEquivalentTo([(StationArt.Verkauf, 1m), (StationArt.Verkauf, 1m), (StationArt.Abgang, 3m), (StationArt.Heute, 2m), (StationArt.Heute, 1m)]);
        Weg.DurchVorgang(e, "v1").Faeden.Should().ContainSingle();
    }

    [Fact]
    public void Netzwerkgebuehr_ZaehltAmAnfangDesWegesMit()
    {
        var e = Bestandsrechner.Berechne(Wallets,
        [
            new Kauf("k", Am(2024, 1, 1), "boerse", "ETH", 10m, 20000m),
            new Transfer("t", Am(2024, 2, 1), "boerse", "ETH", 10m, "ledger", 8m)
        ]);

        var weg = Weg.ZumBestand(e, "ledger", "ETH");

        weg.Ursprung.Single().Menge.Should().Be(10m);
        weg.Fluesse.Single().Should().BeEquivalentTo(new { VonMenge = 10m, NachMenge = 8m });
    }

    [Fact]
    public void Schwund_AendertDenUrsprungNicht()
    {
        var e = Bestandsrechner.Berechne(Wallets,
        [
            new Kauf("k", Am(2019, 1, 1), "boerse", "ETH", 10m, 1000m),
            new Abgang("s", Am(2021, 11, 1), "boerse", "ETH", 2m, AbgangArt.Schwund),
            new Transfer("t", Am(2022, 2, 1), "boerse", "ETH", 8m, "ledger", 8m)
        ]);

        var ursprung = Weg.ZumBestand(e, "ledger", "ETH").Ursprung.Single();
        ursprung.Menge.Should().Be(10m);
        ursprung.Einstand.Should().Be(1000m);
    }

    [Fact]
    public void Fehlbestand_ErscheintAlsUnbelegterUrsprung()
    {
        var e = Bestandsrechner.Berechne(Wallets,
        [
            new Kauf("k", Am(2024, 1, 1), "boerse", "ETH", 1m, 2000m),
            new Verkauf("v", Am(2024, 4, 1), "boerse", "ETH", 3m, 9000m)
        ]);

        Weg.ZumVorgang(e, "v").Ursprung.Select(b => (b.Art, b.Menge))
            .Should().BeEquivalentTo([(BewegungArt.Kauf, 1m), (BewegungArt.Unbelegt, 2m)]);
    }
}
