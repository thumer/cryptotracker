using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoTracker.Application;
using CryptoTracker.Infrastructure;
using FluentAssertions;

namespace CryptoTracker.Tests.Application;

/// <summary>Alle Daten sind erfunden, die Schlüssel entstehen nur für den Test.</summary>
public class SicherungTests
{
    private static readonly RSA Schluessel = RSA.Create(3072);
    private static readonly DateTimeOffset Jetzt = new(2026, 1, 10, 20, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(256 * 1024)]
    [InlineData(256 * 1024 + 1)]
    [InlineData(700_000)]
    public void Verschluesselung_BringtDasselbeZurueck(int laenge)
    {
        var klar = RandomNumberGenerator.GetBytes(laenge);

        var datei = Verschluesselung.Verschluessle(klar, Schluessel);

        Verschluesselung.Entschluessle(datei, Schluessel).Should().Equal(klar);
    }

    [Fact]
    public void Entschluessle_MerktJedeVeraenderungUndJedesFehlendeStueck()
    {
        var datei = Verschluesselung.Verschluessle(RandomNumberGenerator.GetBytes(300_000), Schluessel);
        var ersterBlock = datei.Length - 300_000 - 2 * 21;

        foreach (var stelle in new[] { 40, 100, ersterBlock - 2, ersterBlock, ersterBlock + 10, datei.Length - 1 })
        {
            var kaputt = datei.ToArray();
            kaputt[stelle] ^= 1;
            FluentActions.Invoking(() => Verschluesselung.Entschluessle(kaputt, Schluessel)).Should().Throw<Sicherungsfehler>($"Stelle {stelle}");
        }
        // Genau nach dem ersten Block abgeschnitten: Jeder Block für sich wäre noch gültig.
        FluentActions.Invoking(() => Verschluesselung.Entschluessle(datei[..(ersterBlock + 21 + 256 * 1024)], Schluessel)).Should().Throw<Sicherungsfehler>().WithMessage("*abgeschnitten*");
        FluentActions.Invoking(() => Verschluesselung.Entschluessle([.. datei, 0], Schluessel)).Should().Throw<Sicherungsfehler>();
        using var fremd = RSA.Create(3072);
        FluentActions.Invoking(() => Verschluesselung.Entschluessle(datei, fremd)).Should().Throw<Sicherungsfehler>().WithMessage("*anderen Schlüssel*");
    }

    [Fact]
    public void LiesOeffentlich_NimmtWederPrivateNochKurzeSchluessel()
    {
        using var kurz = RSA.Create(2048);

        FluentActions.Invoking(() => Verschluesselung.LiesOeffentlich(Schluessel.ExportPkcs8PrivateKeyPem())).Should().Throw<Sicherungsfehler>().WithMessage("*privater*");
        FluentActions.Invoking(() => Verschluesselung.LiesOeffentlich(kurz.ExportSubjectPublicKeyInfoPem())).Should().Throw<Sicherungsfehler>().WithMessage("*zu kurz*");
        FluentActions.Invoking(() => Verschluesselung.LiesOeffentlich("Unsinn")).Should().Throw<Sicherungsfehler>();
    }

    [Theory]
    // Stunden seit der letzten Sicherung, Stunden seit der letzten Änderung.
    [InlineData(35, 1, Sicherungslage.Aktuell)]
    [InlineData(37, 1, Sicherungslage.Ueberfaellig)]
    [InlineData(37, 40, Sicherungslage.Aktuell)]
    [InlineData(169, 400, Sicherungslage.Ueberfaellig)]
    public void Lage_WarntFrueherWennSichEtwasGeaendertHat(int gesichert, int geaendert, Sicherungslage lage)
        => Sicherungsregel.Lage(Eingerichtet(Lauf(gesichert, "k")), Jetzt.AddHours(-geaendert), Jetzt).Should().Be(lage);

    [Fact]
    public void Lage_ZaehltNurWasSichMitDemHeutigenSchluesselLesenLaesst()
    {
        Sicherungsregel.Lage(Sicherungseinstellung.Leer, Jetzt, Jetzt).Should().Be(Sicherungslage.NichtEingerichtet);
        Sicherungsregel.Lage(Eingerichtet(Lauf(1, "alt")), Jetzt, Jetzt.AddHours(-99)).Should().Be(Sicherungslage.Wartet);
        Sicherungsregel.Lage(Eingerichtet(Lauf(1, "alt")), Jetzt, Jetzt).Should().Be(Sicherungslage.Ueberfaellig, "seit 100 Stunden kam nichts an");
    }

    private static Sicherungslauf Lauf(int vorStunden, string kennung) => new(Jetzt.AddHours(-vorStunden), "s", Jetzt.AddHours(-vorStunden), 1, kennung);

    private static Sicherungseinstellung Eingerichtet(Sicherungslauf lauf)
        => new(new("pem", "k", Jetzt.AddHours(-100)), new("x", Jetzt.AddHours(-100)), [lauf]);

    [Fact]
    public void Abzug_EnthaeltAllesAusserDemZugangUndUnfertigem()
    {
        using var o = new Testordner();
        o.Quelle.Aendere(e => e with { Schluessel = new("pem", "k", Jetzt) });
        File.WriteAllText(o.Pfad("daten/kurse.json.neu"), "halb");

        o.Quelle.Abzug().Dateien.Select(d => d.Name).Should().BeEquivalentTo(
            "daten.json", "entscheidungen.json", "zuordnungen.json", "finanzamt/Krypto-Nachweis 2024 Anna Fassung 1.pdf", "finanzamt/Krypto-Nachweis 2024 Anna Fassung 1.xlsx");
    }

    [Fact]
    public void Hole_BringtJedeDateiGleichZurueckUndRechnetDasselbe()
    {
        using var o = new Testordner();
        o.Sichere("2026-01-10T20-00-00Z");

        var w = Wiederherstellung.Hole(o.Pfad("nas"), Schluessel.ExportPkcs8PrivateKeyPem(), o.Pfad("neu"));

        w.Gleich.Should().BeTrue();
        w.Liste.Jahre.Should().ContainSingle(j => j.Person == "Anna" && j.Jahr == 2024);
        var neu = new LokalerOrdner(o.Pfad("neu"));
        neu.Abzug().Dateien.Should().BeEquivalentTo(o.Quelle.Abzug().Dateien);
        new Finanzamt(neu, new Nachweisschreiber(), neu, TimeProvider.System).Lade("Anna", 2024, Dateiart.Pdf).Datei.Should().NotBeNull("der festgeschriebene Nachweis ist noch derselbe");
    }

    [Fact]
    public void Hole_NimmtDieNeuesteOderDieGenannte()
    {
        using var o = new Testordner();
        o.Sichere("2026-01-09T20-00-00Z");
        File.WriteAllText(o.Pfad("daten/bericht.md"), "neu dazu");
        o.Sichere("2026-01-10T20-00-00Z");
        var pem = Schluessel.ExportPkcs8PrivateKeyPem();

        Wiederherstellung.Hole(o.Pfad("nas"), pem, o.Pfad("a"));
        Wiederherstellung.Hole(o.Pfad("nas"), pem, o.Pfad("b"), "2026-01-09T20-00-00Z");

        (File.Exists(o.Pfad("a/bericht.md")), File.Exists(o.Pfad("b/bericht.md"))).Should().Be((true, false));
        FluentActions.Invoking(() => Wiederherstellung.Hole(o.Pfad("nas"), pem, o.Pfad("a"))).Should().Throw<Sicherungsfehler>().WithMessage("*nicht leer*");
        FluentActions.Invoking(() => Wiederherstellung.Hole(o.Pfad("nas"), pem, o.Pfad("c"), "../../daten")).Should().Throw<Sicherungsfehler>();
    }

    [Fact]
    public void BeschaedigteSicherung_WirdErkanntUndSchreibtNichts()
    {
        using var o = new Testordner();
        o.Sichere("2026-01-09T20-00-00Z");
        o.Sichere("2026-01-10T20-00-00Z");
        var datei = o.Pfad("nas/sets/2026-01-10T20-00-00Z/database.hbk");
        var inhalt = File.ReadAllBytes(datei);
        inhalt[^40] ^= 1;
        File.WriteAllBytes(datei, inhalt);

        Wiederherstellung.Saetze(o.Pfad("nas")).Select(s => s.Fehler is null).Should().Equal(false, true);
        FluentActions.Invoking(() => Wiederherstellung.Hole(o.Pfad("nas"), Schluessel.ExportPkcs8PrivateKeyPem(), o.Pfad("neu"))).Should().Throw<Sicherungsfehler>();
        Directory.Exists(o.Pfad("neu")).Should().BeFalse();
    }

    [Fact]
    public void Hole_SchreibtNieAusserhalbDesOrdners()
    {
        using var o = new Testordner();
        var boese = new Datenabzug([.. o.Quelle.Abzug().Dateien, new Abzugsdatei("../entkommen.txt", [1])], o.Quelle.Lade());
        o.Lege("2026-01-10T20-00-00Z", Sicherungspaket.Packe(boese, Jetzt, "test"));

        FluentActions.Invoking(() => Wiederherstellung.Hole(o.Pfad("nas"), Schluessel.ExportPkcs8PrivateKeyPem(), o.Pfad("neu"))).Should().Throw<Sicherungsfehler>().WithMessage("*Dateinamen*");
        (File.Exists(o.Pfad("entkommen.txt")), Directory.Exists(o.Pfad("neu"))).Should().Be((false, false));
    }

    [Fact]
    public void Hole_SagtWennEinNachweisFehltOderEtwasAnderesHerauskommt()
    {
        using var o = new Testordner();
        var abzug = o.Quelle.Abzug();
        var paket = Sicherungspaket.Packe(abzug with { Dateien = abzug.Dateien.Where(d => !d.Name.EndsWith(".pdf", StringComparison.Ordinal)).ToList(), Grundlage = new Beispieldaten().Lade() }, Jetzt, "test");
        o.Lege("2026-01-10T20-00-00Z", paket);

        var w = Wiederherstellung.Hole(o.Pfad("nas"), Schluessel.ExportPkcs8PrivateKeyPem(), o.Pfad("neu"));

        w.Gleich.Should().BeFalse();
        w.FehlendeNachweise.Should().ContainSingle().Which.Should().EndWith(".pdf");
        w.Abweichend.Should().NotBeEmpty();
    }

    [Fact]
    public void Pruefe_NimmtNurEinPaketAusDemWiederDasselbeHerauskommt()
    {
        using var o = new Testordner();
        var abzug = o.Quelle.Abzug();
        byte[] Mit(params Abzugsdatei[] dazu) => Sicherungspaket.Packe(abzug with { Dateien = [.. abzug.Dateien, .. dazu] }, Jetzt, "test");

        Wiederherstellung.Pruefe(Mit()).Should().BeEquivalentTo(abzug.Dateien);
        foreach (var name in new[] { "../x.txt", "a/b/c.txt", ".versteckt", "binance.json", "sicherung.json", "C:x", "DATEN.json" })
            FluentActions.Invoking(() => Wiederherstellung.Pruefe(Mit(new Abzugsdatei(name, [1])))).Should().Throw<Sicherungsfehler>(name).WithMessage("*Dateinamen*");
        FluentActions.Invoking(() => Wiederherstellung.Pruefe(Sicherungspaket.Packe(abzug with { Grundlage = new Beispieldaten().Lade() }, Jetzt, "test")))
            .Should().Throw<Sicherungsfehler>().WithMessage("*etwas anderes*");
        FluentActions.Invoking(() => Wiederherstellung.Pruefe(Sicherungspaket.Packe(abzug with { Dateien = abzug.Dateien.Where(d => d.Name != "daten.json").ToList() }, Jetzt, "test")))
            .Should().Throw<Sicherungsfehler>().WithMessage("*fehlen*");
        FluentActions.Invoking(() => Wiederherstellung.Pruefe([1, 2, 3])).Should().Throw<Sicherungsfehler>();
    }

    /// <summary>Ein Datenordner mit einem festgeschriebenen Jahr und daneben ein Ordner, wie ihn das Abholprogramm führt.</summary>
    private sealed class Testordner : IDisposable
    {
        private readonly string _pfad = Directory.CreateTempSubdirectory("cryptotracker-test-").FullName;

        public Testordner()
        {
            Directory.CreateDirectory(Pfad("daten"));
            File.WriteAllText(Pfad("daten/daten.json"), """
                { "Handel": [{ "Id": 1, "Zeit": "2024-02-01T10:00:00+00:00", "Wallet": "w", "VonSymbol": "EUR", "VonMenge": 100, "VonGebuehr": 0, "NachSymbol": "BTC", "NachMenge": 0.003, "NachGebuehr": 0 }], "Transaktionen": [] }
                """);
            File.WriteAllText(Pfad("daten/entscheidungen.json"), """{ "Wallets": [{ "Name": "w", "Person": "Anna" }] }""");
            Quelle = new LokalerOrdner(Pfad("daten"));
            new Finanzamt(Quelle, new Nachweisschreiber(), Quelle, TimeProvider.System).Schreibe("Anna", 2024).Should().BeNull();
        }

        public LokalerOrdner Quelle { get; }

        public string Pfad(string name) => Path.Combine(_pfad, name.Replace('/', Path.DirectorySeparatorChar));

        public void Sichere(string satz) => Lege(satz, Sicherungspaket.Packe(Quelle.Abzug(), Jetzt, "test"));

        public void Lege(string satz, byte[] paket) => Ablage.Lege(Pfad("nas"), satz, Verschluesselung.Kennung(Schluessel), Verschluesselung.Verschluessle(paket, Schluessel));

        public void Dispose() => Directory.Delete(_pfad, recursive: true);
    }
}

/// <summary>Legt eine Sicherung so ab wie das Abholprogramm der Buchhaltung (BackupStore).</summary>
internal static class Ablage
{
    public static void Lege(string nas, string satz, string kennung, byte[] datei)
    {
        var pfad = Directory.CreateDirectory(Path.Combine(nas, "sets", satz)).FullName;
        File.WriteAllBytes(Path.Combine(pfad, "database.hbk"), datei);
        File.WriteAllText(Path.Combine(pfad, "manifest.json"), JsonSerializer.Serialize(new
        {
            format = 1, createdAt = DateTimeOffset.UtcNow, appVersion = "test", keyId = kennung,
            database = new { name = "database.hbk", bytes = datei.Length, sha256 = Convert.ToHexString(SHA256.HashData(datei)).ToLowerInvariant() }, files = Array.Empty<object>()
        }), Encoding.UTF8);
    }
}
