using CryptoTracker.Application.Import;
using CryptoTracker.Domain.Uebernahme;
using FluentAssertions;
using static CryptoTracker.Application.Import.Zeilenzustand;

namespace CryptoTracker.Tests.Import;

public class AbgleichTests
{
    private static readonly DateTimeOffset Zeit = new(2024, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private static Fund Kauf(double sekunden, decimal eth, decimal usdc) => Fund.Tausch(Zeit.AddSeconds(sekunden), "USDC", usdc, "ETH", eth, []);
    private static Fund Aus(double minuten, decimal netto, decimal gebuehr = 0m, string? hash = null) => Fund.Aus(Zeit.AddMinutes(minuten), "SOL", netto, gebuehr, hash, null);

    private static IEnumerable<Zeilenzustand> Zustaende(Fund[] gelesen, params Fund[] vorhanden) => Abgleich.Vergleiche(gelesen, new Daten(
        vorhanden.Where(f => f.Handel is not null).Select(f => f.Handel!).ToList(), vorhanden.Where(f => f.Bewegung is not null).Select(f => f.Bewegung!).ToList())).Select(a => a.Zustand);

    [Fact]
    public void JedeVorhandeneZeileZaehltNurEinmal()
        => Zustaende([Kauf(0, 1m, 2000m), Kauf(0, 1m, 2000m)], Kauf(0, 1m, 2000m)).Should().BeEquivalentTo([Vorhanden, Neu]);

    [Fact]
    public void Teilausfuehrungen_GeltenZusammenAlsDieVorhandeneSumme()
        => Zustaende([Kauf(0, 0.4m, 800m), Kauf(1, 0.6m, 1200m)], Kauf(0, 1m, 2000m)).Should().Equal(Vorhanden, Vorhanden);

    [Fact]
    public void Summe_GiltAlsVorhandenWennDieTeileSchonDaSind()
        => Zustaende([Kauf(0, 1m, 2000m)], Kauf(0, 0.4m, 800m), Kauf(1, 0.6m, 1200m)).Should().Equal(Vorhanden);

    [Fact]
    public void AndereMengeZurSelbenZeit_MussEinePersonAnsehen()
        => Zustaende([Kauf(0, 0.4m, 800m)], Kauf(0, 1m, 2000m)).Should().Equal(Pruefen);

    [Fact]
    public void GleicherKaufEineStundeSpaeter_IstNurVerdaechtig()
        => Zustaende([Kauf(3600, 1m, 2000m)], Kauf(0, 1m, 2000m)).Should().Equal(Pruefen);

    [Fact]
    public void GleicherKaufAmNaechstenTag_IstNeu()
        => Zustaende([Kauf(86400, 1m, 2000m)], Kauf(0, 1m, 2000m)).Should().Equal(Neu);

    [Fact]
    public void Ueberweisung_ErkanntAmHashAuchMitAndererSchreibweiseUndSpaeter()
        => Zustaende([Aus(600, 2m, 0.01m, "0xABCD")], Aus(0, 2m, 0.01m, "abcd")).Should().Equal(Vorhanden);

    [Fact]
    public void Ueberweisung_VerschiedeneHashesSindVerschiedeneUeberweisungen()
        => Zustaende([Aus(1, 2m, 0m, "h1")], Aus(0, 2m, 0m, "h2")).Should().Equal(Neu);

    [Fact]
    public void Ueberweisung_OhneHashZaehltMengeUndZeit()
        => Zustaende([Aus(26, 2m), Aus(500, 2m), Aus(130, 5m)], Aus(0, 2m, 0.01m), Aus(0, 5m)).Should().Equal(Vorhanden, Neu, Pruefen);

    [Fact]
    public void Ausgelassenes_BleibtAusgelassenUndBelegtNichts()
        => Zustaende([Aus(0, 2m) with { Ausgelassen = "x" }, Aus(0, 2m)], Aus(0, 2m)).Should().Equal(Ausgelassen, Vorhanden);
}
