using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using CryptoTracker.Api.Controllers;
using CryptoTracker.Infrastructure;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CryptoTracker.Tests.Application;

/// <summary>Holt über eine echte verschlüsselte Verbindung ab wie die NAS; der Dienst lauscht dabei nur auf diesem Rechner.</summary>
public sealed class AbholdienstTests : IDisposable
{
    private readonly WebApplicationFactory<SicherungController> _app = new WebApplicationFactory<SicherungController>().WithWebHostBuilder(b => b.UseSetting("Sicherung:Port", "0"));
    private readonly HttpClient _oberflaeche;
    private static readonly RSA Schluessel = RSA.Create(3072);

    public AbholdienstTests()
    {
        _oberflaeche = _app.CreateClient();
        _oberflaeche.DefaultRequestHeaders.Add("X-Cryptotracker", "1");
    }

    public void Dispose() => _app.Dispose();

    private Task<HttpResponseMessage> GibSchluessel(string? pem = null)
        => _oberflaeche.PutAsJsonAsync("/api/sicherung/schluessel", new { pem = pem ?? Schluessel.ExportSubjectPublicKeyInfoPem() });

    private async Task<Dictionary<string, string>> LegeZugangAn(string adresse = "127.0.0.1")
    {
        var antwort = await _oberflaeche.PostAsJsonAsync("/api/sicherung/zugang", new { adresse });
        antwort.StatusCode.Should().Be(HttpStatusCode.OK);
        using var zip = new ZipArchive(await antwort.Content.ReadAsStreamAsync());
        return zip.Entries.ToDictionary(e => e.Name, e => { using var r = new StreamReader(e.Open()); return r.ReadToEnd(); });
    }

    private async Task<JsonElement> Stand() => await _oberflaeche.GetFromJsonAsync<JsonElement>("/api/sicherung");

    /// <summary>Vertraut wie die NAS nur dem mitgelieferten Zertifikat und prüft die Adresse.</summary>
    private static HttpClient Nas(IReadOnlyDictionary<string, string> dateien, int port, string? schluessel = null)
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            SslOptions = new SslClientAuthenticationOptions
            {
                CertificateChainPolicy = new X509ChainPolicy
                {
                    TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck,
                    CustomTrustStore = { X509Certificate2.CreateFromPem(dateien["zertifikat.pem"]) }
                }
            }
        }) { BaseAddress = new Uri($"https://127.0.0.1:{port}/") };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", schluessel ?? dateien["token"]);
        return client;
    }

    [Fact]
    public async Task Abholen_LiefertEineSicherungDieSichZurueckspielenLaesst()
    {
        (await GibSchluessel()).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var dateien = await LegeZugangAn();
        var port = (await Stand()).GetProperty("zugang").GetProperty("port").GetInt32();
        using var nas = Nas(dateien, port);

        var plan = await nas.GetFromJsonAsync<JsonElement>("api/backup/plan");
        var datei = await nas.GetByteArrayAsync("api/backup/database");
        (await Stand()).GetProperty("lage").GetString().Should().Be("Wartet", "abgeholt gilt erst, wenn die NAS es meldet");
        var gemeldet = await nas.PostAsJsonAsync("api/backup/completed", new { setName = "2026-01-10T20-00-00Z", databaseBytes = datei.Length, fileCount = 0, fileBytes = 0, clientVersion = "test" });

        plan.GetProperty("keyId").GetString().Should().Be(Verschluesselung.Kennung(Schluessel));
        plan.GetProperty("files").GetArrayLength().Should().Be(0);
        Sicherungspaket.Entpacke(Verschluesselung.Entschluessle(datei, Schluessel)).Dateien.Should().Contain(d => d.Name == "zuordnungen.json");
        gemeldet.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var stand = await Stand();
        stand.GetProperty("lage").GetString().Should().Be("Aktuell");
        stand.GetProperty("laeufe")[0].GetProperty("bytes").GetInt64().Should().Be(datei.Length);
    }

    [Fact]
    public async Task ImHeimnetz_GibtEsNurDieSicherungUndNurMitZugang()
    {
        await GibSchluessel();
        var dateien = await LegeZugangAn();
        var port = (await Stand()).GetProperty("zugang").GetProperty("port").GetInt32();
        using var nas = Nas(dateien, port);
        using var fremd = Nas(dateien, port, "hbk_geraten");
        using var ohneZertifikat = new HttpClient { BaseAddress = nas.BaseAddress };

        foreach (var pfad in new[] { "api/backup/plan", "api/backup/database", "api/bestand", "" })
            (await fremd.GetAsync(pfad)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        foreach (var pfad in new[] { "api/bestand", "api/finanzamt", "api/sicherung", "" })
            (await nas.GetAsync(pfad)).StatusCode.Should().Be(HttpStatusCode.NotFound, pfad);
        await FluentActions.Invoking(() => ohneZertifikat.GetAsync("api/backup/plan")).Should().ThrowAsync<HttpRequestException>();
        (await _oberflaeche.GetAsync("/api/backup/plan")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task NeuerZugang_MachtDenAltenUngueltigUndSperrenBeendetDenDienst()
    {
        await GibSchluessel();
        var alt = await LegeZugangAn();
        var neu = await LegeZugangAn();
        var port = (await Stand()).GetProperty("zugang").GetProperty("port").GetInt32();
        using var mitAltem = Nas(neu, port, alt["token"]);
        using var mitNeuem = Nas(neu, port);

        (await mitAltem.GetAsync("api/backup/plan")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await mitNeuem.GetAsync("api/backup/plan")).StatusCode.Should().Be(HttpStatusCode.OK);
        await _oberflaeche.DeleteAsync("/api/sicherung/zugang");

        using var danach = Nas(neu, port);
        await FluentActions.Invoking(() => danach.GetAsync("api/backup/plan")).Should().ThrowAsync<HttpRequestException>();
        (await Stand()).GetProperty("lage").GetString().Should().Be("NichtEingerichtet");
    }

    [Fact]
    public async Task Einrichten_LehntFalschesAb()
    {
        (await _oberflaeche.PostAsJsonAsync("/api/sicherung/zugang", new { adresse = "localhost" })).StatusCode.Should().Be(HttpStatusCode.BadRequest, "ohne Schlüssel gibt es keinen Zugang");
        (await GibSchluessel(Schluessel.ExportPkcs8PrivateKeyPem())).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await GibSchluessel();
        foreach (var adresse in new[] { "", "pc\n      BOESE: 1", "https://pc", "pc:1", "-pc" })
            (await _oberflaeche.PostAsJsonAsync("/api/sicherung/zugang", new { adresse })).StatusCode.Should().Be(HttpStatusCode.BadRequest, adresse);
        _oberflaeche.DefaultRequestHeaders.Remove("X-Cryptotracker");
        (await _oberflaeche.PostAsJsonAsync("/api/sicherung/zugang", new { adresse = "localhost" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DateienFuerDieNas_SindAusgefuelltUndDerStandVerraetNichts()
    {
        await GibSchluessel();
        var dateien = await LegeZugangAn("192.168.0.10");

        dateien["docker-compose.yml"].Should().Contain("HB_URL: https://192.168.0.10:").And.NotContain("{").And.NotContain("\r");
        dateien["zertifikat.pem"].Should().Contain("BEGIN CERTIFICATE").And.NotContain("PRIVATE");
        (await _oberflaeche.GetStringAsync("/api/sicherung")).Should().NotContain(dateien["token"]).And.NotContain("PRIVATE").And.NotContainEquivalentOf("zertifikat").And.NotContainEquivalentOf("pruefwert");
    }
}
