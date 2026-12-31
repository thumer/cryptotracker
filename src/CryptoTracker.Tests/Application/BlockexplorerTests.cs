using CryptoTracker.Application;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;
using CryptoTracker.Infrastructure;
using FluentAssertions;

namespace CryptoTracker.Tests.Application;

/// <summary>Alle Nummern sind erfunden und nur im Format echt.</summary>
public sealed class BlockexplorerTests
{
    private static readonly string Hex = string.Concat(Enumerable.Repeat("0123456789abcdef", 4));
    private static readonly string Andere = string.Concat(Enumerable.Repeat("fedcba9876543210", 4));
    private static readonly string Trytes = string.Concat(Enumerable.Repeat("ABC9XYZQR", 9));

    [Fact]
    public void Link_JeCoinZumRichtigenExplorer()
    {
        string? Adresse(string symbol, string nummer) => Blockexplorer.Finde(symbol, nummer)?.Adresse;

        Adresse("BTC", Hex).Should().Be($"https://mempool.space/de/tx/{Hex}");
        Adresse("LTC", Hex).Should().Be($"https://litecoinspace.org/de/tx/{Hex}");
        Adresse("DASH", Hex).Should().Be($"https://insight.dash.org/insight/tx/{Hex}");
        Adresse("XRP", Hex).Should().Be($"https://livenet.xrpl.org/transactions/{Hex.ToUpperInvariant()}");
        foreach (var symbol in new[] { "ETH", "USDT", "USDC", "BUSD" })
            Adresse(symbol, "0x" + Hex).Should().Be($"https://etherscan.io/tx/0x{Hex}");
        Adresse("BNB", "0x" + Hex).Should().Be($"https://blockscan.com/tx/0x{Hex}");
        Adresse("IOTA", Hex).Should().Be($"https://archive.explorer.iota.org/chrysalis-mainnet/search/{Hex}");
        Adresse("IOTA", Trytes).Should().Be($"https://archive.explorer.iota.org/legacy-mainnet/search/{Trytes}");
        Adresse("BTC", $" {Hex.ToUpperInvariant()} ").Should().Be($"https://mempool.space/de/tx/{Hex}");
    }

    [Theory]
    [InlineData("BTC", "0x{0}")]
    [InlineData("ETH", "{0}")]
    [InlineData("USDT", "{0}")]
    [InlineData("BNB", "{0}")]
    [InlineData("BTC", "{0}0")]
    [InlineData("BTC", "Internal transfer 12345")]
    [InlineData("BTC", "Off-chain transfer {0}")]
    [InlineData("ETH", "0x{0}/../../address")]
    [InlineData("ETH", "0x{0}?a=1")]
    [InlineData("ETH", "0x{0}\nx")]
    [InlineData("ETH", "https://example.org/0x{0}")]
    [InlineData("BTC", "\"><script>alert(1)</script>")]
    [InlineData("XYZ", "{0}")]
    [InlineData("btc", "{0}")]
    [InlineData(null, "{0}")]
    [InlineData("BTC", "")]
    [InlineData("BTC", null)]
    public void OhnePassendesFormat_GibtEsKeinenLink(string? symbol, string? muster)
        => Blockexplorer.Finde(symbol, muster?.Replace("{0}", Hex)).Should().BeNull();

    [Fact]
    public void FremdeZiffernUndTrytes_SindKeineNummer()
    {
        // Diese Ziffern sind auch „\d“, gehören aber in keine Adresse.
        Blockexplorer.Finde("BTC", Hex[..63] + "٣").Should().BeNull();
        Blockexplorer.Finde("IOTA", Trytes.ToLowerInvariant()).Should().BeNull();
        Blockexplorer.Finde("BTC", Trytes).Should().BeNull();
    }

    [Fact]
    public void Intern_NurBeiCoinsMitExplorerUndOhneBlockchainnummer()
    {
        Blockexplorer.Intern("BTC", "Internal transfer 12345").Should().BeTrue();
        Blockexplorer.Intern("USDT", Hex).Should().BeFalse("das kann ein anderes Netz wie Tron sein");
        Blockexplorer.Intern("BTC", " ").Should().BeFalse();
        Blockexplorer.Intern("XYZ", "Internal transfer 12345").Should().BeFalse();
    }

    private static Vorgangszeile Transfer(string? abgang, string? zugang)
    {
        var zeit = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var entscheidungen = new Entscheidungen { Wallets = [new("boerse", "Anna"), new("ledger", "Anna")] };
        return Vorgangsliste.Erstelle(Grundlage.Berechne(entscheidungen, [],
        [
            new Transaktionszeile(1, zeit, "boerse", false, "BTC", 1.01m, 0.01m, abgang),
            new Transaktionszeile(2, zeit.AddMinutes(5), "ledger", true, "BTC", 1m, 0m, zugang)
        ], new Dictionary<string, decimal?>())).Single();
    }

    [Fact]
    public void Transfer_MitZweiNummernHatZweiLinks()
    {
        var zeile = Transfer(Hex, Andere);

        zeile.Art.Should().Be(Vorgangsart.Transfer);
        zeile.Links.Select(l => (l.Seite, l.Adresse)).Should().Equal(
            (Kettenseite.Abgang, $"https://mempool.space/de/tx/{Hex}"), (Kettenseite.Zugang, $"https://mempool.space/de/tx/{Andere}"));
    }

    [Fact]
    public void Transfer_MitEinerNummerHatEinenLinkOhneSeite()
    {
        foreach (var zeile in new[] { Transfer(Hex, Hex.ToUpperInvariant()), Transfer(Hex, null), Transfer("Internal transfer 1", Hex) })
        {
            zeile.Links.Should().ContainSingle().Which.Should().Be(new Kettenlink("mempool.space", $"https://mempool.space/de/tx/{Hex}"));
            zeile.NurIntern.Should().BeFalse();
        }
    }

    [Fact]
    public void Transfer_NurMitInternerNummerHatKeinenLink()
    {
        Transfer("Internal transfer 1", null).Should().BeEquivalentTo(new { Links = Array.Empty<Kettenlink>(), NurIntern = true });
        Transfer(null, null).Should().BeEquivalentTo(new { Links = Array.Empty<Kettenlink>(), NurIntern = false });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EinzelneBewegungUndGegenwallet_BehaltenIhreNummer(bool eingang)
    {
        var zeile = new Transaktionszeile(1, new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero), "boerse", eingang, "ETH", 1m, 0m, "0x" + Hex);
        var ohne = new Entscheidungen { Wallets = [new("boerse", "Anna"), new("ledger", "Anna")] };
        foreach (var entscheidungen in new[]
        {
            ohne, ohne with { Gegenwallet = new Dictionary<int, string> { [1] = "ledger" } },
            ohne with { Einstufungen = new Dictionary<int, Einstufung> { [1] = eingang ? Einstufung.OhneKosten : Einstufung.Zahlung } }
        })
            Vorgangsliste.Erstelle(Grundlage.Berechne(entscheidungen, [], [zeile], new Dictionary<string, decimal?>()))
                .Single().Links.Should().ContainSingle().Which.Explorer.Should().Be("Etherscan");
    }

    [Fact]
    public void Beispieldaten_ZeigenAlleFaelle()
    {
        var zeilen = Vorgangsliste.Erstelle(new Beispieldaten().Lade());

        zeilen.Should().Contain(z => z.Links.Count == 1).And.Contain(z => z.Links.Count == 2).And.Contain(z => z.NurIntern);
        zeilen.SelectMany(z => z.Links).Should().OnlyContain(l => l.Adresse.StartsWith("https://"));
    }
}
