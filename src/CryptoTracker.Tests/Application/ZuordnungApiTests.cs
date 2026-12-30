using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CryptoTracker.Api.Controllers;
using CryptoTracker.Application;
using CryptoTracker.Domain;
using CryptoTracker.Infrastructure;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CryptoTracker.Tests.Application;

/// <summary>Läuft auf den erfundenen Beispieldaten; ohne angegebenen Ordner kennt die Anwendung keine anderen.</summary>
public class ZuordnungApiTests
{
    private const string Kopf = "X-Cryptotracker";

    private static HttpClient Client(bool mitKopf = true)
    {
        var client = new WebApplicationFactory<ZuordnungController>().CreateClient();
        if (mitKopf)
            client.DefaultRequestHeaders.Add(Kopf, "1");
        return client;
    }

    [Theory]
    [InlineData("PUT", "/api/zuordnung/H1")]
    [InlineData("DELETE", "/api/zuordnung/H1")]
    [InlineData("POST", "/api/zuordnung/H1/probe")]
    [InlineData("POST", "/api/planung/rechnen")]
    [InlineData("POST", "/api/planung/vormerkungen")]
    [InlineData("DELETE", "/api/planung/vormerkungen/x")]
    public async Task Aenderung_VonEinerFremdenSeiteWirdAbgewiesen(string methode, string pfad)
    {
        var antwort = await Client(mitKopf: false).SendAsync(new HttpRequestMessage(new HttpMethod(methode), pfad) { Content = JsonContent.Create(new { }) });

        antwort.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Zuordnung_WirdGespeichertUndLaesstSichZuruecknehmen()
    {
        var client = Client();
        var zeile = (await client.GetFromJsonAsync<JsonElement>("/api/vorgaenge")).EnumerateArray()
            .First(z => z.GetProperty("waehlbar").GetBoolean() && z.GetProperty("art").GetString() == "Tausch").GetProperty("id").GetString();
        var vorher = await client.GetFromJsonAsync<JsonElement>($"/api/zuordnung/{zeile}");
        // Alles so lassen, wie es ist, und damit ausdrücklich bestätigen.
        var teile = vorher.GetProperty("posten").EnumerateArray().Where(p => p.GetProperty("gewaehlt").GetDecimal() > 0m)
            .Select(p => new Zuordnung(p.GetProperty("id").GetString()!, p.GetProperty("gewaehlt").GetDecimal())).ToList();

        var gespeichert = await client.PutAsJsonAsync($"/api/zuordnung/{zeile}", new Zuordnungseingabe(teile, true, "Bestätigt"));
        var nachher = await client.GetFromJsonAsync<JsonElement>($"/api/zuordnung/{zeile}");
        var zurueck = await client.DeleteAsync($"/api/zuordnung/{zeile}");
        var amEnde = await client.GetFromJsonAsync<JsonElement>($"/api/zuordnung/{zeile}");

        gespeichert.StatusCode.Should().Be(HttpStatusCode.NoContent);
        nachher.GetProperty("eintrag").GetProperty("begruendung").GetString().Should().Be("Bestätigt");
        zurueck.StatusCode.Should().Be(HttpStatusCode.NoContent);
        amEnde.GetProperty("eintrag").ValueKind.Should().Be(JsonValueKind.Null);
        amEnde.GetProperty("verlauf").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public void Ordner_BehaeltDieEntscheidungenNachDemNeustart()
    {
        var pfad = Directory.CreateTempSubdirectory("cryptotracker-test-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(pfad, "daten.json"), """{ "Handel": [], "Transaktionen": [] }""");
            File.WriteAllText(Path.Combine(pfad, "entscheidungen.json"), """{ "Wallets": [] }""");
            var eintrag = new Zuordnungseintrag("H1", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), [new Zuordnung("H2/H3", 0.1234567890123456789m)], true, "für später");

            var ordner = new LokalerOrdner(pfad);
            ordner.Lade().Buch.Eintraege.Should().BeEmpty();
            ordner.Aendere(b => b.Mit(eintrag));

            ordner.Lade().Buch.Eintraege.Should().ContainSingle("die Anwendung rechnet sofort damit");
            new LokalerOrdner(pfad).Lade().Buch.Eintraege.Single().Should().BeEquivalentTo(eintrag);
            Directory.GetFiles(pfad, "*.neu").Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(pfad, recursive: true);
        }
    }
}
