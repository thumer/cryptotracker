using System.Text;
using CryptoTracker.Application;
using CryptoTracker.Infrastructure;
using CryptoTracker.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CryptoTracker.Anmeldung.Tests;

/// <summary>Die Daten in einer echten Datenbank. Alle Inhalte sind erfunden.</summary>
public sealed class DatenbankspeicherTests : IAsyncLifetime
{
    private static readonly Bearbeiter Anna = new(Guid.NewGuid(), "Anna");

    private readonly string _verbindung = TestDatabase.NewConnectionString();

    public Task InitializeAsync() => TestDatabase.MigrateAsync(_verbindung);

    public Task DisposeAsync() => TestDatabase.DropAsync(_verbindung);

    private Datenbankspeicher Speicher() => new(new Fabrik(_verbindung), new Person(), TimeProvider.System);

    private AppDbContext Datenbank() => StandaloneAppDbContext.Create(_verbindung);

    private static Abzugsdatei Datei(string name, string inhalt) => new(name, Encoding.UTF8.GetBytes(inhalt));

    private static string? Text(byte[]? inhalt) => inhalt is null ? null : Encoding.UTF8.GetString(inhalt);

    [Fact]
    public void Schreibe_LegtJedesMalEineNeueFassungAnUndMerktSichWer()
    {
        var speicher = Speicher();
        speicher.Lies("a").Should().BeNull();

        speicher.Schreibe([Datei("a", "eins"), Datei("b", "x")]);
        speicher.Schreibe([Datei("a", "zwei")]);
        speicher.Schreibe([Datei("a", "zwei")]);

        Text(speicher.Lies("a")).Should().Be("zwei");
        Text(Speicher().Lies("a")).Should().Be("zwei", "nach einem Neustart ist es dasselbe");
        speicher.Stand().Select(d => (d.Name, d.Nummer)).Should().Equal(("a", 2), ("b", 1));
        using var db = Datenbank();
        db.Dateien.Where(d => d.Name == "a").OrderBy(d => d.Nummer).AsEnumerable().Select(d => (Text(d.Inhalt), d.Benutzer, d.BenutzerId)).Should().Equal(
            [("eins", "Anna", Anna.Id), ("zwei", "Anna", Anna.Id)], "gleicher Inhalt gibt keine neue Fassung");
    }

    [Fact]
    public void Schreibe_SchreibtAllesOderNichts_WennJemandDazwischenkommt()
    {
        var (einer, anderer) = (Speicher(), Speicher());
        einer.Schreibe([Datei("a", "eins")]);
        einer.Lies("a");
        anderer.Lies("a");
        anderer.Schreibe([Datei("a", "vom anderen")]);

        FluentActions.Invoking(() => einer.Schreibe([Datei("neu", "x"), Datei("a", "von mir")])).Should().Throw<Gleichzeitigfehler>();

        Text(einer.Lies("a")).Should().Be("vom anderen");
        einer.Lies("neu").Should().BeNull();
        einer.Schreibe([Datei("a", "von mir")]);
        Text(anderer.Lies("a")).Should().Be("von mir", "nach dem Lesen geht es wieder");
    }

    [Theory]
    [InlineData("UPDATE core.Dateien SET Benutzer = N'x'")]
    [InlineData("DELETE FROM core.Dateien")]
    public async Task GespeicherteFassungen_LassenSichNichtAendernUndNichtLoeschen(string befehl)
    {
        Speicher().Schreibe([Datei("a", "eins")]);
        await using var db = Datenbank();

        await FluentActions.Invoking(() => db.Database.ExecuteSqlRawAsync(befehl)).Should().ThrowAsync<SqlException>().WithMessage("*append-only*");

        Text(Speicher().Lies("a")).Should().Be("eins");
    }

    [Fact]
    public void Einstellungen_StehenInKeinerSicherungUndLassenSichLoeschen()
    {
        var ablage = new Datenablage(Speicher());
        ablage.Merke("w", new("key", "geheim", DateTimeOffset.UtcNow));
        ablage.Aendere(e => e with { Schluessel = new("pem", "k", DateTimeOffset.UtcNow) });

        new Datenablage(Speicher()).Einstellung().Schluessel!.Kennung.Should().Be("k");
        ablage.Abzug().Dateien.Should().BeEmpty();
        ablage.Leer.Should().BeTrue();
        ablage.Merke("w", null);
        ablage.Zugang("w").Should().BeNull();
        using var db = Datenbank();
        db.Einstellungen.Select(e => e.Name).Should().Equal("sicherung.json");
    }

    [Fact]
    public void LeereAblage_RechnetMitNichtsUndNimmtGenauEineSicherungAuf()
    {
        var ablage = new Datenablage(Speicher());
        ablage.Lade().Buch.Jahre.Should().BeEmpty();
        Abzugsdatei[] dateien = [Datei("daten.json", """{ "Handel": [], "Transaktionen": [] }"""), Datei("entscheidungen.json", """{ "Wallets": [{ "Name": "w", "Person": "Anna" }] }""")];

        ablage.SpieleEin(dateien);

        ablage.Abzug().Dateien.Should().BeEquivalentTo(dateien);
        FluentActions.Invoking(() => ablage.SpieleEin(dateien)).Should().Throw<Sicherungsfehler>().WithMessage("*schon Daten*");
    }

    private sealed class Fabrik(string verbindung) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => StandaloneAppDbContext.Create(verbindung);
    }

    private sealed class Person : IBearbeiterquelle
    {
        public Bearbeiter Aktuell => Anna;
    }
}
