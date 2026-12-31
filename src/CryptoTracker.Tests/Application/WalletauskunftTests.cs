using CryptoTracker.Application;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;
using FluentAssertions;

namespace CryptoTracker.Tests.Application;

/// <summary>Alle Fälle sind erfunden.</summary>
public class WalletauskunftTests
{
    private static readonly DateOnly Heute = new(2026, 12, 30);

    private static DateTimeOffset Am(int jahr, int monat, int tag) => new(jahr, monat, tag, 12, 0, 0, TimeSpan.Zero);

    private static Grundlage Aus(params Vorgang[] vorgaenge)
    {
        var entscheidungen = new Entscheidungen
        {
            Wallets = [new("markt", "Anna"), new("handel", "Anna"), new("berts_markt", "Bert"), new("nie", "Bert")],
            Walletnamen = new Dictionary<string, string> { ["markt"] = "Markt", ["handel"] = "Handelsplatz", ["berts_markt"] = "Markt" }
        };
        return new Grundlage(entscheidungen, new Uebernahmeergebnis(vorgaenge, [], []), Bestandsrechner.Berechne(entscheidungen.Wallets, vorgaenge), [], false);
    }

    /// <summary>Zehn Coins gehen zum Handelsplatz, vier kommen über Bert ein zweites Mal hin, eine geht dort verloren.</summary>
    private static readonly Vorgang[] HinUndZurueck =
    [
        new Kauf("k1", Am(2023, 1, 1), "markt", "BTC", 4m, 400m),
        new Kauf("k2", Am(2023, 2, 1), "markt", "BTC", 8m, 1600m),
        new Transfer("hin", Am(2023, 3, 1), "markt", "BTC", 10m, "handel", 10m),
        new Transfer("zuBert", Am(2023, 4, 1), "handel", "BTC", 4m, "berts_markt", 4m),
        new Transfer("vonBert", Am(2023, 5, 1), "berts_markt", "BTC", 4m, "handel", 4m),
        new Abgang("weg", Am(2023, 6, 1), "handel", "BTC", 1m, AbgangArt.Verloren),
        new Transfer("zurueck", Am(2023, 7, 1), "handel", "BTC", 9m, "markt", 9m),
        new Verkauf("v", Am(2023, 8, 1), "markt", "BTC", 11m, 3300m)
    ];

    [Fact]
    public void DurchWallet_ZaehltCoinsDieZweimalHierWarenNurEinmal()
    {
        var weg = Weg.DurchWallet(Aus(HinUndZurueck).Ergebnis, "handel", "BTC");

        // Zwei der zwölf Coins blieben immer am Markt und gehören nicht dazu.
        weg.Ursprung.Sum(b => b.Menge).Should().Be(10m);
        weg.Faeden.Sum(f => f.Schritte[^1].Menge).Should().Be(10m);
        weg.Enden.GroupBy(e => e.Art).Select(g => (g.Key, g.Sum(e => e.Menge))).Should().BeEquivalentTo([(BewegungArt.Verkauf, 9m), (BewegungArt.Abgang, 1m)]);
        weg.Faeden.Sum(f => f.Einstand).Should().Be(weg.Ursprung.Sum(b => b.Einstand));
    }

    [Fact]
    public void Auskunft_StelltHineinUndHerausGegenueberUndNenntDenVerlust()
    {
        var a = Walletauskunft.Erstelle(Aus(HinUndZurueck), "handel", "BTC", Heute)!;

        a.Hinein.Select(z => (z.Art, z.Walletname, z.Person, z.Menge)).Should()
            .BeEquivalentTo([(Vorgangsart.Transfer, "Markt", "Anna", 10m), (Vorgangsart.Uebergabe, "Markt", "Bert", 4m)]);
        a.Heraus.Select(z => (z.Art, z.Person, z.Menge)).Should()
            .BeEquivalentTo([(Vorgangsart.Transfer, (string?)"Anna", 9m), (Vorgangsart.Uebergabe, "Bert", 4m), (Vorgangsart.Verloren, null, 1m)]);
        a.Heute.Should().Be(0m);
        a.Saetze.Should().Equal(
            "Hinein kamen 14 BTC, heraus gingen 14 BTC. Heute ist nichts mehr da.",
            "4 BTC kamen nach einem Umweg ein zweites Mal und zählen deshalb öfter.",
            "Von anderen eigenen Wallets kamen 14 BTC, dorthin gingen 13 BTC: 1 BTC weniger.");
    }

    [Fact]
    public void Auskunft_NenntKaufUndVerkaufNurFuerDieCoinsDieHierWaren()
    {
        var a = Walletauskunft.Erstelle(Aus(HinUndZurueck), "handel", "BTC", Heute)!;

        a.Anfaenge.Should().ContainSingle().Which.Should().Match<Geldzeile>(z => z.Art == Vorgangsart.Kauf && z.Menge == 10m && z.Euro == 1600m);
        a.Enden.Single(z => z.Art == Vorgangsart.Verkauf).Should().Match<Geldzeile>(z => z.Menge == 9m && z.Euro == 2700m && z.Walletname == "Markt");
        a.Enden.Single(z => z.Art == Vorgangsart.Verloren).Euro.Should().BeNull();
        a.Bild.Stationen.Where(s => s.Wallet == "handel" && s.Symbol == "BTC" && s.Art != StationArt.Abgang).Sum(s => s.Menge).Should().Be(14m);
    }

    [Fact]
    public void Auskunft_ZeigtTauschRestUndGebuehrGetrennt()
    {
        var a = Walletauskunft.Erstelle(Aus(
            new Kauf("a", Am(2024, 1, 1), "handel", "ETH", 5m, 5000m),
            new Tausch("t", Am(2024, 2, 1), "handel", "ETH", 2m, "BTC", 0.1m, null),
            new Transfer("raus", Am(2024, 3, 1), "handel", "ETH", 1m, "markt", 0.9m)), "handel", "ETH", Heute)!;

        a.Hinein.Should().ContainSingle().Which.Should().Match<Walletzeile>(z => z.Art == Vorgangsart.Kauf && z.Euro == 5000m && z.Wallet == null);
        a.Heraus.Select(z => (z.Art, z.Wallet, z.Symbol, z.Menge)).Should()
            .BeEquivalentTo([(Vorgangsart.Tausch, (string?)null, (string?)"BTC", 2m), (Vorgangsart.Transfer, "markt", null, 1m)]);
        a.Heute.Should().Be(2m);
        a.Enden.Should().OnlyContain(z => z.Art == null).And.HaveCount(3);
        a.Saetze.Should().Equal("Hinein kamen 5 ETH, heraus gingen 3 ETH. Heute sind noch 2 ETH da.");
    }

    [Fact]
    public void Schwund_StehtAlsEigeneZeileUndDieSummenGehenAuf()
    {
        var a = Walletauskunft.Erstelle(Aus(
            new Kauf("a", Am(2024, 1, 1), "handel", "ETH", 10m, 5000m),
            new Abgang("s", Am(2024, 2, 1), "handel", "ETH", 2m, AbgangArt.Schwund),
            new Transfer("raus", Am(2024, 3, 1), "handel", "ETH", 4m, "markt", 4m)), "handel", "ETH", Heute)!;

        a.Heraus.Select(z => (z.Art, z.Menge)).Should().BeEquivalentTo([(Vorgangsart.Fehltausch, 2m), (Vorgangsart.Transfer, 4m)]);
        a.Heute.Should().Be(4m);
    }

    [Fact]
    public void Alle_NenntAuchLeereWalletsAberKeineUnbenutzten()
    {
        var grundlage = Aus([.. HinUndZurueck, new Kauf("neu", Am(2024, 1, 1), "markt", "BTC", 1m, 500m)]);

        Walletauskunft.Alle(grundlage).Select(w => (w.Wallet, w.Leer)).Should().Equal(("markt", false), ("handel", true), ("berts_markt", true));
        Walletauskunft.Erstelle(grundlage, "nie", "BTC", Heute).Should().BeNull();
    }
}
