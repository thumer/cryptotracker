using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CryptoTracker.Infrastructure;
using FluentAssertions;

namespace CryptoTracker.Anmeldung.Tests;

/// <summary>Die Sicherung in der laufenden Anwendung, vom Einrichten bis zum Zurückspielen. Alle Daten sind erfunden.</summary>
public sealed class AbholenTests : IAsyncLifetime
{
    private static readonly RSA Schluessel = RSA.Create(3072);

    private readonly ApiFactory _app = new(("App:PublicUrl", "https://tracker.example.invalid"));
    private HttpClient _admin = null!;

    public async Task InitializeAsync()
    {
        await _app.InitializeAsync();
        (_admin, _) = await _app.SignInNewUserAsync(isAdmin: true);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private Task<HttpResponseMessage> GibSchluessel(string? pem = null)
        => _admin.PutAsJsonAsync("/api/sicherung/schluessel", new { pem = pem ?? Schluessel.ExportSubjectPublicKeyInfoPem() });

    private async Task<Dictionary<string, string>> LegeZugangAn()
    {
        var antwort = await _admin.PostAsync("/api/sicherung/zugang", null);
        antwort.StatusCode.Should().Be(HttpStatusCode.OK);
        using var zip = new ZipArchive(await antwort.Content.ReadAsStreamAsync());
        return zip.Entries.ToDictionary(e => e.Name, e => { using var r = new StreamReader(e.Open()); return r.ReadToEnd(); });
    }

    private Task<JsonElement> Stand() => _admin.GetFromJsonAsync<JsonElement>("/api/sicherung");

    /// <summary>Wie das Abholprogramm: kein Cookie, nur der Zugangsschlüssel und der Kopf der Buchhaltung.</summary>
    private HttpClient Nas(string schluessel)
    {
        var client = _app.CreateClient();
        client.DefaultRequestHeaders.Add("X-HB-Client", "backup-tool/test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", schluessel);
        return client;
    }

    private static MultipartFormDataContent Paket(byte[] inhalt) => new() { { new ByteArrayContent(inhalt), "paket", "paket.zip" } };

    private static byte[] Beispielpaket()
    {
        var ordner = Directory.CreateTempSubdirectory("cryptotracker-test-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(ordner, "daten.json"), """
                { "Handel": [{ "Id": 1, "Zeit": "2024-02-01T10:00:00+00:00", "Wallet": "w", "VonSymbol": "EUR", "VonMenge": 100, "VonGebuehr": 0, "NachSymbol": "BTC", "NachMenge": 0.003, "NachGebuehr": 0 }], "Transaktionen": [] }
                """);
            File.WriteAllText(Path.Combine(ordner, "entscheidungen.json"), """{ "Wallets": [{ "Name": "w", "Person": "Anna" }] }""");
            return Sicherungspaket.Packe(new LokalerOrdner(ordner).Abzug(), DateTimeOffset.UtcNow, "test");
        }
        finally
        {
            Directory.Delete(ordner, recursive: true);
        }
    }

    [Fact]
    public async Task VomEinspielenBisZumAbholen_KommtDasselbeWiederHeraus()
    {
        (await Stand()).GetProperty("leer").GetBoolean().Should().BeTrue();
        (await _admin.PostAsync("/api/sicherung/einspielen", Paket(Beispielpaket()))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _admin.PostAsync("/api/sicherung/einspielen", Paket(Beispielpaket()))).StatusCode.Should().Be(HttpStatusCode.BadRequest, "Bestehendes wird nie überschrieben");
        (await _admin.GetStringAsync("/api/bestand")).Should().Contain("BTC");
        (await GibSchluessel()).StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var nas = Nas((await LegeZugangAn())["token"]);

        var plan = await nas.GetFromJsonAsync<JsonElement>("/api/backup/plan");
        var datei = await nas.GetByteArrayAsync("/api/backup/database");
        (await Stand()).GetProperty("lage").GetString().Should().Be("Wartet", "abgeholt gilt erst, wenn die NAS es meldet");
        var gemeldet = await nas.PostAsJsonAsync("/api/backup/completed", new { setName = "2026-01-10T20-00-00Z", databaseBytes = datei.Length, fileCount = 0, fileBytes = 0, clientVersion = "test" });

        plan.GetProperty("keyId").GetString().Should().Be(Verschluesselung.Kennung(Schluessel));
        plan.GetProperty("files").GetArrayLength().Should().Be(0);
        Wiederherstellung.Pruefe(Verschluesselung.Entschluessle(datei, Schluessel)).Should().BeEquivalentTo(Wiederherstellung.Pruefe(Beispielpaket()));
        gemeldet.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var stand = await Stand();
        stand.GetProperty("lage").GetString().Should().Be("Aktuell");
        stand.GetProperty("laeufe")[0].GetProperty("bytes").GetInt64().Should().Be(datei.Length);
    }

    [Fact]
    public async Task Zugangsschluessel_OeffnetNurDieSicherungUndNiemandSonstKommtHin()
    {
        await GibSchluessel();
        var alt = (await LegeZugangAn())["token"];
        var neu = (await LegeZugangAn())["token"];
        using var nas = Nas(neu);
        using var niemand = _app.CreateWebClient();
        var (person, _) = await _app.SignInNewUserAsync();

        foreach (var falsch in new[] { "hbk_geraten", alt, "" })
            (await Nas(falsch).GetAsync("/api/backup/database")).StatusCode.Should().Be(HttpStatusCode.Unauthorized, falsch);
        (await nas.GetAsync("/api/backup/plan")).StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var pfad in new[] { "/api/bestand", "/api/finanzamt", "/api/sicherung", "/api/users" })
            (await nas.GetAsync(pfad)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, pfad);
        foreach (var client in new[] { niemand, person, _admin })
            (await client.GetAsync("/api/backup/plan")).IsSuccessStatusCode.Should().BeFalse("auch eine angemeldete Person holt hier nichts ab");

        await _admin.DeleteAsync("/api/sicherung/zugang");
        (await nas.GetAsync("/api/backup/plan")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Einrichten_DarfNurEineAdministratorin()
    {
        var (person, _) = await _app.SignInNewUserAsync();

        (await person.GetAsync("/api/bestand")).StatusCode.Should().Be(HttpStatusCode.OK, "die Daten selbst sieht jeder Zugang");
        (await person.GetAsync("/api/sicherung")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await person.PostAsync("/api/sicherung/zugang", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await person.PostAsync("/api/sicherung/einspielen", Paket(Beispielpaket()))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await person.PutAsJsonAsync("/api/sicherung/schluessel", new { pem = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OhneSchluessel_GehtNichtsHinaus()
    {
        (await _admin.PostAsync("/api/sicherung/zugang", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GibSchluessel(Schluessel.ExportPkcs8PrivateKeyPem())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _admin.PostAsync("/api/sicherung/einspielen", Paket([1, 2, 3]))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _admin.PostAsync("/api/sicherung/einspielen", new MultipartFormDataContent())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DateienFuerDieNas_SindAusgefuelltUndDerStandVerraetNichts()
    {
        await GibSchluessel();
        var dateien = await LegeZugangAn();

        dateien.Keys.Should().BeEquivalentTo("docker-compose.yml", "token");
        dateien["docker-compose.yml"].Should().Contain("HB_URL: https://tracker.example.invalid\n").And.NotContain("{").And.NotContain("\r").And.NotContain(dateien["token"]);
        (await _admin.GetStringAsync("/api/sicherung")).Should().NotContain(dateien["token"]).And.NotContain("PRIVATE").And.NotContainEquivalentOf("pruefwert");
    }
}
