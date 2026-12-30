using CryptoTracker.Domain;
using FluentAssertions;

namespace CryptoTracker.Tests.Domain;

public class VerkaufsplanTests
{
    private static readonly DateTimeOffset Heute = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<Posten> Bestand = Bestandsrechner.Berechne(
        [new Wallet("w", "Anna")],
        [
            new Kauf("alt", new(2019, 1, 1, 0, 0, 0, TimeSpan.Zero), "w", "BTC", 1m, 4000m),
            new Kauf("neu", new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), "w", "BTC", 1m, 40000m)
        ]).Bestand;

    [Fact]
    public void Plan_RuehrtDenGesperrtenAltbestandNichtAn()
    {
        var plan = Verkaufsplan.Berechne(Bestand, "w", "BTC", 1.5m, 50000m, Heute);

        plan.Teile.Should().ContainSingle().Which.PostenId.Should().Be("neu");
        plan.Fehlmenge.Should().Be(0.5m);
        plan.Steuer.Should().Be(2750m);
    }

    [Fact]
    public void Plan_SperrtAuchEineZuordnungAufDenAltbestandOhneFreigabe()
    {
        var plan = Verkaufsplan.Berechne(Bestand, "w", "BTC", 0.5m, 50000m, Heute, zuordnung: [new("alt", 0.5m)]);

        plan.Teile.Should().OnlyContain(t => t.Topf == Topf.Neubestand);
    }

    [Fact]
    public void Plan_MitFreigabeIstDerAltbestandSteuerfrei()
    {
        var plan = Verkaufsplan.Berechne(Bestand, "w", "BTC", 1m, 50000m, Heute, Topf.Altbestand, altbestandFreigegeben: true);

        plan.Teile.Should().ContainSingle().Which.Behandlung.Should().Be(Behandlung.Steuerfrei);
        plan.Steuer.Should().Be(0m);
    }

    [Fact]
    public void Jahresergebnis_TrenntGewinneUndVerlusteUndGleichtSieAus()
    {
        DateTimeOffset Am(int j, int m) => new(j, m, 1, 12, 0, 0, TimeSpan.Zero);
        var e = Bestandsrechner.Berechne([new Wallet("w", "Anna")],
        [
            new Kauf("a", Am(2024, 1), "w", "BTC", 1m, 1000m),
            new Kauf("b", Am(2024, 1), "w", "ETH", 1m, 1000m),
            new Verkauf("v1", Am(2025, 2), "w", "BTC", 1m, 3000m),
            new Verkauf("v2", Am(2025, 3), "w", "ETH", 1m, 400m) { Zahlung = true }
        ]);

        var j = Jahresergebnis.Berechne(e, "Anna", 2025);

        j.Kz174.Should().Be(2000m);
        j.Kz176.Should().Be(600m);
        j.DavonZahlungen.Should().Be(-600m);
        j.OffeneSteuer.Should().Be(385m);
        j.Vollstaendig.Should().BeTrue();
    }
}
