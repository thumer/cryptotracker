using CryptoTracker.Application;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;
using FluentAssertions;

namespace CryptoTracker.Tests.Application;

/// <summary>Alle Fälle sind erfunden.</summary>
public class FinanzamtTests
{
    private static DateTimeOffset Am(int jahr, int monat, int tag) => new(jahr, monat, tag, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Alt- und Neubestand, ein Verkauf mit Gewinn 2024 und einer 2025, dazu Bert, der nichts davon hat.</summary>
    private static readonly Vorgang[] Vorgaenge =
    [
        new Kauf("alt", Am(2019, 1, 1), "boerse", "BTC", 1m, 4000m),
        new Kauf("neu1", Am(2023, 5, 1), "boerse", "BTC", 1m, 20000m),
        new Kauf("neu2", Am(2023, 6, 1), "boerse", "BTC", 1m, 30000m),
        new Transfer("t", Am(2023, 7, 1), "boerse", "BTC", 1m, "ledger", 1m),
        new Verkauf("v24", Am(2024, 6, 1), "boerse", "BTC", 0.5m, 32500m),
        new Verkauf("v25", Am(2025, 6, 1), "boerse", "BTC", 0.25m, 5000m),
        new Kauf("bert", Am(2024, 2, 1), "berts_ledger", "ETH", 1m, 2000m)
    ];

    private sealed class Quelle(params Vorgang[] vorgaenge) : IGrundlagenquelle, INachweisablage, INachweisschreiber
    {
        public Vorgang[] Vorgaenge { get; set; } = vorgaenge;
        public Zuordnungsbuch Buch { get; private set; } = Zuordnungsbuch.Leer;
        public Dictionary<string, byte[]> Dateien { get; } = [];

        public Grundlage Lade()
        {
            var e = new Entscheidungen { Wallets = [new("boerse", "Anna"), new("ledger", "Anna"), new("berts_ledger", "Bert")] };
            return new Grundlage(e, new Uebernahmeergebnis(Vorgaenge, [], []), Bestandsrechner.Berechne(e.Wallets, Vorgaenge, Buch.Zuordnungen()), [], false) { Buch = Buch };
        }

        public void Aendere(Func<Zuordnungsbuch, Zuordnungsbuch> aenderung) => Buch = aenderung(Buch);
        public void Lege(string name, byte[] inhalt) => Dateien.Add(name, inhalt);
        public byte[]? Hole(string name) => Dateien.GetValueOrDefault(name);
        public byte[] Excel(Nachweis n, Nachweisstand s) => System.Text.Encoding.UTF8.GetBytes($"xlsx {n.Ergebnis.Kz174} {s.Fassung}");
        public byte[] Pdf(Nachweis n, Nachweisstand s) => System.Text.Encoding.UTF8.GetBytes($"pdf {n.Ergebnis.Kz174} {s.Fassung}");
    }

    private sealed class Uhr(DateTimeOffset jetzt) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => jetzt;
    }

    private static Finanzamt Amt(Quelle q, DateTimeOffset? jetzt = null) => new(q, q, q, new Uhr(jetzt ?? Am(2025, 12, 30)));

    [Fact]
    public void Nachweis_NenntVerkaufMitKennzahlHerkunftUndBestand()
    {
        var n = Nachweis.Erstelle(new Quelle(Vorgaenge).Lade(), "Anna", 2024);

        // Durchschnittspreis (20.000 + 30.000) / 2 = 25.000 je BTC, für 0,5 also 12.500.
        n.Ergebnis.Kz174.Should().Be(20000m);
        n.Ergebnis.OffeneSteuer.Should().Be(5500m);
        n.Einschaetzung.Bedarf.Should().Be(Erklaerungsbedarf.Erklaeren);
        var v = n.Veraeusserungen.Should().ContainSingle().Subject;
        v.Teile.Should().ContainSingle(t => t.Kennzahl == 174 && t.Gewinn == 20000m && t.Topf == Topf.Neubestand);
        v.Herkunft.Sum(f => f.Menge).Should().Be(0.5m);
        v.Herkunft.Should().OnlyContain(f => f.Schritte[0].Art == BewegungArt.Kauf);
        var neu = n.Bestand.Single(b => b.Walletname == "boerse" && b.Topf == Topf.Neubestand);
        (neu.Anfang, neu.Ende, neu.KostenEnde).Should().Be((1m, 0.5m, 12500m));
        n.Vorgaenge.Should().OnlyContain(z => z.Person == "Anna");
    }

    [Fact]
    public void Nachweis_StimmtInSichMitDenKennzahlenUeberein()
    {
        foreach (var jahr in new[] { 2024, 2025 })
        {
            var n = Nachweis.Erstelle(new Quelle(Vorgaenge).Lade(), "Anna", jahr);
            var teile = n.Veraeusserungen.SelectMany(v => v.Teile).ToList();

            teile.Where(t => t.Kennzahl == 174).Sum(t => t.Gewinn).Should().Be(n.Ergebnis.Kz174);
            (-teile.Where(t => t.Kennzahl == 176).Sum(t => t.Gewinn)).Should().Be(n.Ergebnis.Kz176);
        }
    }

    [Theory]
    [InlineData("12522", Erklaerungsbedarf.Kleinbetrag)]
    [InlineData("12522.01", Erklaerungsbedarf.Erklaeren)]
    [InlineData("12000", Erklaerungsbedarf.NurVerlust)]
    [InlineData("12500", Erklaerungsbedarf.Nichts)]
    public void Einschaetzung_RichtetSichNachDerFreigrenze(string erloes, Erklaerungsbedarf bedarf)
    {
        var betrag = decimal.Parse(erloes, System.Globalization.CultureInfo.InvariantCulture);
        var vorgaenge = Vorgaenge.Select(v => v is Verkauf { Id: "v24" } k ? k with { ErloesEur = betrag } : v).ToArray();

        Nachweis.Erstelle(new Quelle(vorgaenge).Lade(), "Anna", 2024).Einschaetzung.Bedarf.Should().Be(bedarf);
    }

    [Theory]
    [InlineData("1440", Erklaerungsbedarf.Kleinbetrag)]
    [InlineData("1440.01", Erklaerungsbedarf.Erklaeren)]
    public void Einschaetzung_KenntDieFreigrenzeFuerSpekulation(string erloes, Erklaerungsbedarf bedarf)
    {
        var betrag = decimal.Parse(erloes, System.Globalization.CultureInfo.InvariantCulture);
        var quelle = new Quelle(new Kauf("k", Am(2020, 1, 1), "boerse", "BTC", 1m, 1000m), new Verkauf("v", Am(2020, 6, 1), "boerse", "BTC", 1m, betrag));

        Nachweis.Erstelle(quelle.Lade(), "Anna", 2020).Einschaetzung.Bedarf.Should().Be(bedarf);
    }

    [Fact]
    public void Nachweis_ZeigtBeimTauschVonAltbestandDenWegDesAltenCoins()
    {
        var quelle = new Quelle(
            new Kauf("k", Am(2019, 1, 1), "boerse", "BTC", 1m, 4000m),
            new Tausch("x", Am(2024, 1, 1), "boerse", "BTC", 1m, "ETH", 20m, 40000m));

        var v = Nachweis.Erstelle(quelle.Lade(), "Anna", 2024).Veraeusserungen.Single();

        (v.Art, v.NachSymbol, v.Teile.Single().Kennzahl).Should().Be((RealisierungArt.Tausch, "ETH", null));
        v.Herkunft.Single().Schritte.Select(s => (s.VorgangId, s.Symbol)).Should().Equal(("k", "BTC"));
    }

    [Fact]
    public void Schreibe_LegtDateienAbUndLiefertGenauDiese()
    {
        var q = new Quelle(Vorgaenge);
        var amt = Amt(q);
        amt.Lade("Anna", 2024, Dateiart.Pdf).Datei!.Name.Should().Contain("Entwurf");

        amt.Schreibe("Anna", 2024).Should().BeNull();

        q.Dateien.Keys.Should().BeEquivalentTo("Krypto-Nachweis 2024 Anna Fassung 1.xlsx", "Krypto-Nachweis 2024 Anna Fassung 1.pdf");
        amt.Lade("Anna", 2024, Dateiart.Pdf).Datei!.Inhalt.Should().Equal(q.Dateien["Krypto-Nachweis 2024 Anna Fassung 1.pdf"]);
        amt.Jahre().Single(j => j is { Person: "Anna", Jahr: 2024 }).Festgeschrieben.Should().NotBeNull();
        amt.Schreibe("Anna", 2024).Should().Contain("schon festgeschrieben");
    }

    [Fact]
    public void Lade_MerktWennEineAbgelegteDateiVeraendertWurde()
    {
        var q = new Quelle(Vorgaenge);
        Amt(q).Schreibe("Anna", 2024);
        q.Dateien["Krypto-Nachweis 2024 Anna Fassung 1.pdf"] = [1, 2, 3];

        var (datei, fehler) = Amt(q).Lade("Anna", 2024, Dateiart.Pdf);

        datei.Should().BeNull();
        fehler.Should().Contain("verändert");
    }

    [Fact]
    public void Schreibe_LehntEinLaufendesUndEinUnvollstaendigesJahrAb()
    {
        var ohneKurs = Vorgaenge.Select(v => v is Verkauf { Id: "v24" } k ? k with { ErloesEur = null } : v).ToArray();

        Amt(new Quelle(Vorgaenge)).Schreibe("Anna", 2025).Should().Contain("läuft noch");
        Amt(new Quelle(Vorgaenge), Am(2026, 1, 1)).Schreibe("Anna", 2025).Should().BeNull();
        Amt(new Quelle(ohneKurs)).Schreibe("Anna", 2024).Should().Contain("Tageskurs");
        Amt(new Quelle(Vorgaenge)).Schreibe("Niemand", 2024).Should().NotBeNull();
    }

    [Fact]
    public void FestgeschriebenesJahr_LaesstKeineAndereZuordnungZu()
    {
        var q = new Quelle(Vorgaenge);
        Amt(q).Schreibe("Anna", 2024);

        // Im Jahr selbst, auch ohne jede Änderung.
        Zuordnen.Entscheide(q.Lade(), "v24", [new("neu2", 0.5m)], false, null, Am(2025, 12, 30)).Fehler.Should().Contain("2024").And.Contain("festgeschrieben");
        // Davor, weil damit andere Coins zum Verkauf übrig wären.
        var davor = Zuordnen.Entscheide(q.Lade(), "t", [new("alt", 1m)], true, null, Am(2025, 12, 30));
        davor.Eintrag.Should().BeNull();
        davor.Fehler.Should().Contain("2024");
        Zuordnen.Berechne(q.Lade(), "t", [new("alt", 1m)]).Festgeschrieben.Should().NotBeNull();
        // Danach ist alles frei.
        var danach = Nachweis.Erstelle(q.Lade(), "Anna", 2025).Veraeusserungen.Single().Herkunft.Single();
        danach.Menge.Should().Be(0.25m);
        Zuordnen.Entscheide(q.Lade(), "v25", [new("alt", 0.25m)], true, null, Am(2025, 12, 30)).Fehler.Should().BeNull();
    }

    [Fact]
    public void FestgeschriebenesJahr_LaesstAuchDasAufhebenNichtZu()
    {
        var q = new Quelle(Vorgaenge);
        q.Aendere(b => b.Mit(new Zuordnungseintrag("t", Am(2025, 1, 1), [new("neu2", 1m)], false, null)));
        Amt(q).Schreibe("Anna", 2024);

        Zuordnen.Hebeauf(q.Lade(), "t", Am(2025, 12, 30)).Fehler.Should().Contain("2024");
        Amt(q).Oeffne("Anna", 2024, "Beleg gefunden").Should().BeNull();
        Zuordnen.Hebeauf(q.Lade(), "t", Am(2025, 12, 30)).Fehler.Should().BeNull();
    }

    [Fact]
    public void Verjaehre_VermerktDasJahrOhneDieBetraegeZuAendern()
    {
        var amt = Amt(new Quelle(Vorgaenge), Am(2030, 1, 1));
        Jahreszeile Zeile() => amt.Jahre().Single(j => j is { Person: "Anna", Jahr: 2024 });
        var vorher = Zeile();
        amt.Zeige("Anna", 2024)!.Verjaehrbar.Should().BeTrue();

        amt.Verjaehre("Anna", 2024, true).Should().BeNull();

        Zeile().Should().Be(vorher with { Verjaehrt = Am(2030, 1, 1) });
        amt.Zeige("Anna", 2024)!.Verjaehrt.Should().NotBeNull();
        amt.Jahre().Where(j => j.Verjaehrt is not null).Should().ContainSingle("der Vermerk gilt nur für diese Person und dieses Jahr");
        amt.Verjaehre("Anna", 2024, false).Should().BeNull();
        Zeile().Should().Be(vorher);
    }

    [Fact]
    public void Verjaehre_LehntZuJungeFestgeschriebeneUndFremdeJahreAb()
    {
        var q = new Quelle(Vorgaenge);
        Amt(q, Am(2029, 12, 30)).Verjaehre("Anna", 2024, true).Should().Contain("1. Jänner 2030");
        Amt(q, Am(2029, 12, 30)).Zeige("Anna", 2024)!.Verjaehrbar.Should().BeFalse();
        Amt(q, Am(2030, 1, 1)).Verjaehre("Niemand", 2024, true).Should().NotBeNull();
        Amt(q, Am(2030, 1, 1)).Zeige("Bert", 2024)!.Verjaehrbar.Should().BeFalse("dort ist nichts zu erklären");

        Amt(q, Am(2030, 1, 1)).Schreibe("Anna", 2024);

        Amt(q, Am(2030, 1, 1)).Verjaehre("Anna", 2024, true).Should().Contain("festgeschrieben");
        Amt(q, Am(2030, 1, 1)).Zeige("Anna", 2024)!.Verjaehrbar.Should().BeFalse();
        q.Buch.Verjaehrungen.Should().BeEmpty();
    }

    [Fact]
    public void Sperre_GiltNurFuerDiePersonUndIhreCoins()
    {
        var q = new Quelle(Vorgaenge);
        Amt(q).Schreibe("Bert", 2024).Should().BeNull();

        Zuordnen.Entscheide(q.Lade(), "v24", [new("neu2", 0.5m)], false, null, Am(2025, 12, 30)).Fehler.Should().BeNull();
    }

    [Fact]
    public void Oeffne_VerlangtEinenGrundUndBehaeltDieAlteFassung()
    {
        var q = new Quelle(Vorgaenge);
        var amt = Amt(q);
        amt.Schreibe("Anna", 2024);

        amt.Oeffne("Anna", 2024, "  ").Should().Contain("Grund");
        amt.Oeffne("Anna", 2024, "Beleg gefunden").Should().BeNull();
        amt.Lade("Anna", 2024, Dateiart.Excel).Datei!.Name.Should().Contain("Entwurf");
        amt.Schreibe("Anna", 2024).Should().BeNull();

        var fassungen = amt.Zeige("Anna", 2024)!.Fassungen;
        fassungen.Select(f => (f.Fassung, f.Gueltig, f.Grund)).Should().Equal((2, true, null), (1, false, "Beleg gefunden"));
        amt.Lade("Anna", 2024, Dateiart.Excel, 1).Datei!.Name.Should().Contain("Fassung 1");
        q.Dateien.Should().HaveCount(4);
    }

    [Fact]
    public void NeueDaten_WerdenAlsAbweichungGemeldetUndAendernDieFassungNicht()
    {
        var q = new Quelle(Vorgaenge);
        var amt = Amt(q);
        amt.Schreibe("Anna", 2024);
        amt.Zeige("Anna", 2024)!.Abweichung.Should().BeNull();

        q.Vorgaenge = [.. Vorgaenge, new Kauf("spaeter", Am(2025, 7, 1), "boerse", "BTC", 1m, 90000m)];
        amt.Zeige("Anna", 2024)!.Abweichung.Should().BeNull("ein späterer Kauf berührt das Jahr nicht");

        q.Vorgaenge = [.. Vorgaenge, new Kauf("nachgetragen", Am(2024, 1, 15), "boerse", "BTC", 1m, 40000m)];
        amt.Zeige("Anna", 2024)!.Abweichung.Should().Contain("ein anderes");
        amt.Jahre().Single(j => j is { Person: "Anna", Jahr: 2024 }).WeichtAb.Should().BeTrue();
        amt.Zeige("Anna", 2024)!.Fassungen.Single().Ergebnis.Kz174.Should().Be(20000m);
    }

    [Fact]
    public void FuerBuchhaltung_LiefertGenauDasVereinbarteFormat()
    {
        var q = new Quelle(Vorgaenge);
        var amt = Amt(q);
        amt.Schreibe("Anna", 2024);
        var abschluss = q.Buch.Abschluss("Anna", 2024)!;

        var datei = amt.FuerBuchhaltung("Anna", 2024).Datei!;

        datei.Name.Should().Be("Krypto-Jahresergebnis 2024 Anna Fassung 1.json");
        // Wort für Wort: Darauf verlässt sich ein anderes Programm. Jede Änderung hier braucht eine neue Version.
        var soll = $$"""
            {
              "art": "cryptotracker-jahresergebnis",
              "version": 1,
              "person": "Anna",
              "jahr": 2024,
              "fassung": 1,
              "festgeschrieben": "2025-12-30T12:00:00+00:00",
              "kennzahlen": {
                "171": 0.00,
                "172": 0.00,
                "173": 0.00,
                "174": 20000.00,
                "175": 0.00,
                "176": 0.00
              },
              "spekulation": 0.00,
              "einbehalteneSteuerFehlt": false,
              "pruefsumme": "{{abschluss.Pruefsumme}}",
              "nachweise": [
                {
                  "name": "Krypto-Nachweis 2024 Anna Fassung 1.pdf",
                  "sha256": "{{abschluss.Pdf.Sha256}}"
                },
                {
                  "name": "Krypto-Nachweis 2024 Anna Fassung 1.xlsx",
                  "sha256": "{{abschluss.Excel.Sha256}}"
                }
              ]
            }
            """.ReplaceLineEndings("\n");
        string.Equals(System.Text.Encoding.UTF8.GetString(datei.Inhalt), soll, StringComparison.Ordinal).Should().BeTrue();
    }

    [Fact]
    public void FuerBuchhaltung_GibtNurDieGueltigeFassungHeraus()
    {
        var q = new Quelle(Vorgaenge);
        var amt = Amt(q);
        amt.FuerBuchhaltung("Anna", 2024).Should().Match<(Nachweisdatei? Datei, string? Fehler)>(x => x.Datei == null && x.Fehler!.Contains("nicht festgeschrieben"));
        amt.FuerBuchhaltung("Niemand", 2024).Should().Be((null, null));

        amt.Schreibe("Anna", 2024);
        q.Vorgaenge = [.. Vorgaenge, new Kauf("nachgetragen", Am(2024, 1, 15), "boerse", "BTC", 1m, 40000m)];
        Text(amt).Should().Contain("\"174\": 20000", "gemeldet wird, was festgeschrieben ist");

        amt.Oeffne("Anna", 2024, "Beleg gefunden");
        amt.FuerBuchhaltung("Anna", 2024).Datei.Should().BeNull();
        amt.Schreibe("Anna", 2024);
        Text(amt).Should().Contain("\"fassung\": 2").And.NotContain("\"174\": 20000");

        static string Text(Finanzamt amt) => System.Text.Encoding.UTF8.GetString(amt.FuerBuchhaltung("Anna", 2024).Datei!.Inhalt);
    }

    [Fact]
    public void FuerBuchhaltung_NenntSpekulationVor2022OhneKennzahlen()
    {
        var amt = Amt(new Quelle(new Kauf("k", Am(2020, 1, 1), "boerse", "BTC", 1m, 1000m), new Verkauf("v", Am(2020, 6, 1), "boerse", "BTC", 1m, 1500.55m)));
        amt.Schreibe("Anna", 2020).Should().BeNull();

        System.Text.Encoding.UTF8.GetString(amt.FuerBuchhaltung("Anna", 2020).Datei!.Inhalt).Should().Contain("\"kennzahlen\": null").And.Contain("\"spekulation\": 500.55");
    }

    [Fact]
    public void Uebergabe_SagtWennDieEinbehalteneSteuerFehlt()
    {
        var ergebnis = new Jahresergebnis("Änne", 2024, 0m, 0m, 100m, 0m, 0m, 0m, 0m, 0m, 0m, true);
        var abschluss = new Jahresabschluss(1, ergebnis, "p", new("x", "1"), new("y", "2"));

        var uebergabe = Buchhaltungsuebergabe.Aus(new Jahreseintrag("Änne", 2024, Am(2025, 1, 1), abschluss, null), abschluss);

        uebergabe.EinbehalteneSteuerFehlt.Should().BeTrue();
        System.Text.Encoding.UTF8.GetString(uebergabe.AlsJson()).Should().Contain("Änne");
    }
}
