using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CryptoTracker.Application.Import;
using FluentAssertions;

namespace CryptoTracker.Tests.Import;

/// <summary>Läuft auf den erfundenen Beispieldaten; Binance ist dort durch eine erfundene Börse ersetzt.</summary>
public class ImportApiTests
{
    private const string Binance = "/api/import/boerse/anna_binance";

    private static HttpClient Client(bool mitKopf = true)
    {
        var client = new Beispielanwendung().CreateClient();
        if (mitKopf)
            client.DefaultRequestHeaders.Add("X-Cryptotracker", "1");
        return client;
    }

    private static MultipartFormDataContent Datei(string wallet, string inhalt) => new()
    {
        { new StringContent(wallet), "wallet" },
        { new ByteArrayContent(Encoding.UTF8.GetBytes(inhalt)), "dateien", "trades.csv" }
    };

    private static async Task<JsonElement> Json(HttpResponseMessage antwort)
    {
        antwort.StatusCode.Should().Be(HttpStatusCode.OK);
        return await antwort.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Theory]
    [InlineData("POST", "/api/import/vorschau")]
    [InlineData("POST", "/api/import/vorschau/x")]
    [InlineData("DELETE", "/api/import/x")]
    [InlineData("POST", "/api/import/wallets")]
    [InlineData("PUT", "/api/import/einordnung/T1")]
    [InlineData("PUT", Binance + "/schluessel")]
    [InlineData("POST", Binance + "/abruf")]
    public async Task Aenderung_VonEinerFremdenSeiteWirdAbgewiesen(string methode, string pfad)
        => (await Client(mitKopf: false).SendAsync(new HttpRequestMessage(new HttpMethod(methode), pfad) { Content = JsonContent.Create(new { }) })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

    [Fact]
    public async Task Datei_VonDerVorschauBisZumZuruecknehmen()
    {
        var client = Client();
        var vorschau = await Json(await client.PostAsync("/api/import/vorschau", Datei("anna_binance", "Date(UTC),Pair,Side,Price,Executed,Amount,Fee\n2026-03-01 10:00:00,SOLUSDC,BUY,100,1SOL,100USDC,0USDC")));
        vorschau.GetProperty("zeilen")[0].GetProperty("zustand").GetString().Should().Be("Neu");

        var ergebnis = await Json(await client.PostAsJsonAsync($"/api/import/vorschau/{vorschau.GetProperty("id").GetString()}", new { zeilen = new[] { 0 } }));
        ergebnis.GetProperty("gespeichert").GetInt32().Should().Be(1);
        (await client.GetFromJsonAsync<JsonElement>("/api/import")).GetProperty("importe").GetArrayLength().Should().Be(1);

        (await client.DeleteAsync($"/api/import/{ergebnis.GetProperty("id").GetString()}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetFromJsonAsync<JsonElement>("/api/import")).GetProperty("importe").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task UnbekannteDatei_KommtAlsVerstaendlicherSatzZurueck()
    {
        var antwort = await Client().PostAsync("/api/import/vorschau", Datei("anna_binance", "a,b\n1,2"));

        antwort.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await antwort.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString().Should().Contain("kein Export, den ich kenne");
    }

    [Fact]
    public async Task Binance_VomSchluesselBisZurVorschau()
    {
        var client = Client();
        (await client.PutAsJsonAsync(Binance + "/schluessel", new { schluessel = "handeln", geheimnis = "abc" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.GetFromJsonAsync<JsonElement>(Binance)).GetProperty("schluesselSeit").ValueKind.Should().Be(JsonValueKind.Null);

        (await client.PutAsJsonAsync(Binance + "/schluessel", new { schluessel = "beispiel", geheimnis = "streng-geheim" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.PostAsJsonAsync(Binance + "/abruf", new { ab = "2026-01-01" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var text = "";
        for (var i = 0; i < 200 && !text.Contains("\"laeuft\":false"); i++)
        {
            await Task.Delay(50);
            text = await client.GetStringAsync(Binance);
        }
        text.Should().NotContain("streng-geheim").And.NotContain("\"beispiel\"");
        var vorschau = JsonDocument.Parse(text).RootElement.GetProperty("lauf").GetProperty("vorschau");
        vorschau.GetProperty("zeilen").EnumerateArray().Count(z => z.GetProperty("zustand").GetString() == "Neu").Should().Be(12);

        (await client.DeleteAsync(Binance + "/schluessel")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetFromJsonAsync<JsonElement>(Binance)).GetProperty("schluesselSeit").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("anna_marktplatz", "bitcoin.de", "beispiel", "BTC", 0.1198)]
    [InlineData("bert_broker", "Bitpanda", null, "SOL", 1.054)]
    public async Task WeitereBoersen_VomSchluesselBisZumGeprueftenStand(string wallet, string boerse, string? schluessel, string coin, double echt)
    {
        var client = Client();
        var pfad = $"/api/import/boerse/{wallet}";
        (await client.PutAsJsonAsync(pfad + "/schluessel", new { schluessel = schluessel is null ? null : "handeln", geheimnis = "handeln" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.PutAsJsonAsync(pfad + "/schluessel", new { schluessel, geheimnis = "beispiel" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.PostAsJsonAsync(pfad + "/abruf", new { ab = "2026-01-01" })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lauf = default(JsonElement);
        for (var i = 0; i < 200 && (lauf.ValueKind == JsonValueKind.Undefined || lauf.GetProperty("laeuft").GetBoolean()); i++)
        {
            await Task.Delay(50);
            lauf = (await client.GetFromJsonAsync<JsonElement>(pfad)).GetProperty("lauf");
        }
        lauf.GetProperty("vorschau").GetProperty("zeilen").EnumerateArray().Should().Contain(z => z.GetProperty("zustand").GetString() == "Neu");

        var stand = (await client.GetFromJsonAsync<JsonElement>("/api/staende")).GetProperty("wallets").EnumerateArray().Single(w => w.GetProperty("wallet").GetString() == wallet);
        stand.GetProperty("boerse").GetString().Should().Be(boerse);
        stand.GetProperty("staende")[0].GetProperty("quelle").GetString().Should().Be("Boerse");
        stand.GetProperty("staende")[0].GetProperty("coins").EnumerateArray().Single(c => c.GetProperty("symbol").GetString() == coin).GetProperty("echt").GetDouble().Should().Be(echt);
    }

    [Theory]
    [InlineData("Binance (Anna)", Boerse.Binance)]
    [InlineData("Bitcoin.de", Boerse.BitcoinDe)]
    [InlineData("Bitpanda", Boerse.Bitpanda)]
    [InlineData("Ledger neu", null)]
    public void Boerse_WirdAmNamenDesWalletsErkannt(string anzeige, Boerse? erwartet) => Boersen.Erkenne(anzeige).Should().Be(erwartet);

    [Fact]
    public async Task DirektAbrufen_NurFuerBekannteBoersen()
        => (await Client().GetAsync("/api/import/boerse/anna_ledger")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
}
