using System.Net;
using System.Text.Json;
using CryptoTracker.Api.Controllers;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CryptoTracker.Tests.Application;

/// <summary>Läuft auf den erfundenen Beispieldaten.</summary>
public class BuchhaltungApiTests
{
    [Fact]
    public async Task Uebergabe_GibtEsErstNachDemFestschreibenUndOhneEinzelneVorgaenge()
    {
        using var app = new WebApplicationFactory<FinanzamtController>();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Cryptotracker", "1");

        (await client.GetAsync("/api/finanzamt/Anna/2024/buchhaltung")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await client.GetAsync("/api/finanzamt/Niemand/2024/buchhaltung")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.PutAsync("/api/finanzamt/Anna/2024/abschluss", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var antwort = await client.GetAsync("/api/finanzamt/Anna/2024/buchhaltung");

        antwort.StatusCode.Should().Be(HttpStatusCode.OK);
        antwort.Content.Headers.ContentDisposition!.FileNameStar.Should().Be("Krypto-Jahresergebnis 2024 Anna Fassung 1.json");
        var inhalt = JsonDocument.Parse(await antwort.Content.ReadAsStringAsync()).RootElement;
        inhalt.EnumerateObject().Select(f => f.Name).Should().Equal(
            "art", "version", "person", "jahr", "fassung", "festgeschrieben", "kennzahlen", "spekulation", "einbehalteneSteuerFehlt", "pruefsumme", "nachweise");
    }
}
