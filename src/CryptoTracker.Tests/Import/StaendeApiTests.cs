using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace CryptoTracker.Tests.Import;

public class StaendeApiTests
{
    private static HttpClient Client(bool mitKopf = true)
    {
        var client = new Beispielanwendung().CreateClient();
        if (mitKopf)
            client.DefaultRequestHeaders.Add("X-Cryptotracker", "1");
        return client;
    }

    [Theory]
    [InlineData("POST", "/api/staende")]
    [InlineData("PUT", "/api/staende/s1/notiz")]
    [InlineData("DELETE", "/api/staende/s1")]
    [InlineData("POST", "/api/staende/bilder")]
    public async Task Aenderung_VonEinerFremdenSeiteWirdAbgewiesen(string methode, string pfad)
        => (await Client(mitKopf: false).SendAsync(new HttpRequestMessage(new HttpMethod(methode), pfad) { Content = JsonContent.Create(new { }) })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

    [Fact]
    public async Task Stand_VomEintragenBisZumLoeschen()
    {
        var client = Client();
        async Task<JsonElement> Erster() => (await client.GetFromJsonAsync<JsonElement>("/api/staende")).GetProperty("wallets").EnumerateArray()
            .Single(w => w.GetProperty("wallet").GetString() == "bert_ledger").GetProperty("staende")[0];
        var vorher = (await Erster()).GetProperty("id").GetString();

        (await client.GetFromJsonAsync<JsonElement>("/api/staende/bert_ledger/berechnet?tag=2026-12-30")).GetArrayLength().Should().Be(2);
        var eingabe = new { wallet = "bert_ledger", tag = "2026-12-30", mengen = new[] { new { symbol = "BTC", menge = 0.1339m } }, notiz = "" };
        (await client.PostAsJsonAsync("/api/staende", eingabe)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var stand = await Erster();
        stand.GetProperty("abweichungen").GetInt32().Should().Be(0);
        stand.GetProperty("quelle").GetString().Should().Be("Eingetragen");

        (await client.PostAsJsonAsync("/api/staende", eingabe with { wallet = "fremd" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.DeleteAsync($"/api/staende/{stand.GetProperty("id").GetString()}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Erster()).GetProperty("id").GetString().Should().Be(vorher);
    }

    [Fact]
    public async Task Bild_KommtAlsVorschlagZurueck()
    {
        var client = Client();
        var bild = new MultipartFormDataContent { { new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), "bilder", "bild" } };
        var antwort = await client.PostAsync("/api/staende/bilder", bild);
        antwort.StatusCode.Should().Be(HttpStatusCode.OK);
        (await antwort.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("coins").GetArrayLength().Should().BeGreaterThan(1);
        var text = new MultipartFormDataContent { { new ByteArrayContent("kein Bild"u8.ToArray()), "bilder", "bild" } };
        (await client.PostAsync("/api/staende/bilder", text)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
