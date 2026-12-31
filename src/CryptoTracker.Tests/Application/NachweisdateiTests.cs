using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using CryptoTracker.Api.Controllers;
using CryptoTracker.Application;
using CryptoTracker.Infrastructure;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace CryptoTracker.Tests.Application;

/// <summary>Öffnet die fertigen Dateien wieder; alle Daten sind die erfundenen Beispieldaten.</summary>
public class NachweisdateiTests
{
    private static readonly Nachweisstand Stand = new(new DateTimeOffset(2026, 1, 2, 9, 0, 0, TimeSpan.Zero), 1);

    private static Nachweis Beispiel(int jahr) => Nachweis.Erstelle(new Beispieldaten().Lade(), "Anna", jahr);

    [Fact]
    public void Excel_RechnetAusDenZeilenDieselbenKennzahlen()
    {
        var n = Beispiel(2024);
        using var mappe = new XLWorkbook(new MemoryStream(new Nachweisschreiber().Excel(n, Stand)));

        n.Ergebnis.Kz174.Should().BePositive("sonst prüft dieser Test nichts");
        var blatt = mappe.Worksheet("Übersicht");
        foreach (var (kennzahl, betrag) in new[] { (172, n.Ergebnis.Kz172), (174, n.Ergebnis.Kz174), (176, n.Ergebnis.Kz176) })
        {
            var zeile = blatt.RowsUsed().Single(z => z.Cell(1).Value.IsNumber && z.Cell(1).GetValue<int>() == kennzahl);
            zeile.Cell(3).GetValue<decimal>().Should().Be(betrag);
            Math.Round((decimal)zeile.Cell(4).CachedValue.GetNumber(), 2).Should().Be(betrag);
        }

        mappe.Worksheet("Veräußerungen").RowsUsed().Skip(1).Should().HaveCount(n.Veraeusserungen.Sum(v => v.Teile.Count));
        mappe.Worksheet("Bestände").RowsUsed().Skip(1).Should().HaveCount(n.Bestand.Count);
    }

    [Fact]
    public void Excel_LiestEineNotizNieAlsFormel()
    {
        var n = Beispiel(2025);
        var boese = n with { Veraeusserungen = n.Veraeusserungen.Select(v => v with { Notiz = "=1+1" }).ToList() };
        using var mappe = new XLWorkbook(new MemoryStream(new Nachweisschreiber().Excel(boese, Stand)));

        var zelle = mappe.Worksheet("Veräußerungen").Cell(2, 14);

        (zelle.HasFormula, zelle.GetText()).Should().Be((false, "=1+1"));
    }

    [Fact]
    public void Excel_ZeigtGanzeMengenOhneHaengendesKomma()
    {
        using var mappe = new XLWorkbook(new MemoryStream(new Nachweisschreiber().Excel(Beispiel(2024), Stand)));

        var menge = mappe.Worksheet("Veräußerungen").Cell(2, 6);

        (menge.GetValue<decimal>(), menge.Style.NumberFormat.Format).Should().Be((20m, "#,##0"));
    }

    [Fact]
    public void Pdf_EnthaeltErgebnisVerkaufUndHerkunft()
    {
        using var pdf = PdfDocument.Open(new Nachweisschreiber().Pdf(Beispiel(2024), Stand));
        var text = string.Join(' ', pdf.GetPages().Select(p => ContentOrderTextExtractor.GetText(p))).ReplaceLineEndings(" ");

        text.Should().Contain("Nachweis Kryptowährungen 2024").And.Contain("Fassung 1").And.Contain("Erfundene Beispieldaten")
            .And.Contain("20 SOL um 4.600,00 €").And.Contain("Kauf 28.11.2022").And.Contain("Kennzahl 174");
    }

    [Theory]
    [InlineData("PUT", "/api/finanzamt/Anna/2024/abschluss")]
    [InlineData("POST", "/api/finanzamt/Anna/2024/oeffnen")]
    [InlineData("PUT", "/api/finanzamt/Anna/2024/verjaehrung")]
    public async Task Festschreiben_VonEinerFremdenSeiteWirdAbgewiesen(string methode, string pfad)
    {
        var client = new Beispielanwendung().CreateClient();

        var antwort = await client.SendAsync(new HttpRequestMessage(new HttpMethod(methode), pfad) { Content = JsonContent.Create(new { }) });

        antwort.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Schnittstelle_SchreibtFestSperrtUndOeffnetWieder()
    {
        var client = new Beispielanwendung().CreateClient();
        client.DefaultRequestHeaders.Add("X-Cryptotracker", "1");

        (await client.PutAsync("/api/finanzamt/Anna/2023/abschluss", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var pdf = await client.GetAsync("/api/finanzamt/Anna/2023/Pdf");
        var nochmal = await client.GetByteArrayAsync("/api/finanzamt/Anna/2023/Pdf");
        var tausch = (await client.GetFromJsonAsync<JsonElement>("/api/vorgaenge")).EnumerateArray()
            .First(z => z.GetProperty("art").GetString() == "Tausch" && z.GetProperty("tag").GetString()!.StartsWith("2023", StringComparison.Ordinal)).GetProperty("id").GetString();
        var zuordnung = await client.GetFromJsonAsync<JsonElement>($"/api/zuordnung/{tausch}");
        var gewaehlt = zuordnung.GetProperty("posten").EnumerateArray().Where(p => p.GetProperty("gewaehlt").GetDecimal() > 0m)
            .Select(p => new CryptoTracker.Domain.Zuordnung(p.GetProperty("id").GetString()!, p.GetProperty("gewaehlt").GetDecimal())).ToList();
        var gesperrt = await client.PutAsJsonAsync($"/api/zuordnung/{tausch}", new Zuordnungseingabe(gewaehlt));
        var ohneGrund = await client.PostAsJsonAsync("/api/finanzamt/Anna/2023/oeffnen", new { });
        var geoeffnet = await client.PostAsJsonAsync("/api/finanzamt/Anna/2023/oeffnen", new { grund = "Probe" });
        var frei = await client.PutAsJsonAsync($"/api/zuordnung/{tausch}", new Zuordnungseingabe(gewaehlt));

        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        nochmal.Should().Equal(await pdf.Content.ReadAsByteArrayAsync(), "es ist die abgelegte Datei, nicht eine neue");
        zuordnung.GetProperty("festgeschrieben").GetString().Should().Contain("2023");
        gesperrt.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        ohneGrund.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        geoeffnet.StatusCode.Should().Be(HttpStatusCode.NoContent);
        frei.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync("/api/finanzamt/Niemand/2023")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public void Ordner_BehaeltAbschlussUndDateienNachDemNeustart()
    {
        var pfad = Directory.CreateTempSubdirectory("cryptotracker-test-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(pfad, "daten.json"), """
                { "Handel": [{ "Id": 1, "Zeit": "2024-02-01T10:00:00+00:00", "Wallet": "w", "VonSymbol": "EUR", "VonMenge": 100, "VonGebuehr": 0, "NachSymbol": "BTC", "NachMenge": 0.003, "NachGebuehr": 0 }], "Transaktionen": [] }
                """);
            File.WriteAllText(Path.Combine(pfad, "entscheidungen.json"), """{ "Wallets": [{ "Name": "w", "Person": "Anna" }] }""");
            Finanzamt Amt() { var o = new LokalerOrdner(pfad); return new Finanzamt(o, new Nachweisschreiber(), o, TimeProvider.System); }

            Amt().Schreibe("Anna", 2024).Should().BeNull();

            var (datei, fehler) = Amt().Lade("Anna", 2024, Dateiart.Excel);
            fehler.Should().BeNull();
            datei!.Name.Should().Be("Krypto-Nachweis 2024 Anna Fassung 1.xlsx");
            Amt().Zeige("Anna", 2024)!.Abweichung.Should().BeNull("gespeichert und neu gerechnet ist es dasselbe");
            File.Exists(Path.Combine(pfad, "finanzamt", datei.Name)).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(pfad, recursive: true);
        }
    }
}
