using CryptoTracker.Application;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

public sealed record Oeffnungseingabe(string? Grund);

public sealed record Verjaehrungseingabe(bool Verjaehrt);

/// <summary>Je Person und Jahr das Ergebnis, der Nachweis und das Festschreiben.</summary>
[ApiController]
[Route("api/finanzamt")]
public sealed class FinanzamtController(Finanzamt finanzamt) : ControllerBase
{
    [HttpGet(Name = "ListJahre")]
    public IReadOnlyList<Jahreszeile> List() => finanzamt.Jahre();

    [HttpGet("{person}/{jahr:int}", Name = "GetJahr")]
    public ActionResult<Jahresantwort> Get(string person, int jahr) => finanzamt.Zeige(person, jahr) is { } antwort ? antwort : NotFound();

    /// <summary>Die festgeschriebene Datei; ist das Jahr offen, ein Entwurf.</summary>
    [HttpGet("{person}/{jahr:int}/{art}", Name = "DownloadNachweis")]
    public IActionResult Download(string person, int jahr, Dateiart art, [FromQuery] int? fassung)
    {
        var (datei, fehler) = finanzamt.Lade(person, jahr, art, fassung);
        if (datei is null)
            return fehler is null ? NotFound() : Problem(title: fehler, statusCode: 409);
        return File(datei.Inhalt, art == Dateiart.Pdf ? "application/pdf" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", datei.Name);
    }

    /// <summary>Das festgeschriebene Ergebnis für die Buchhaltung, siehe docs/BUCHHALTUNG.md.</summary>
    [HttpGet("{person}/{jahr:int}/buchhaltung", Name = "DownloadBuchhaltungsuebergabe")]
    public IActionResult Buchhaltung(string person, int jahr)
    {
        var (datei, fehler) = finanzamt.FuerBuchhaltung(person, jahr);
        if (datei is null)
            return fehler is null ? NotFound() : Problem(title: fehler, statusCode: 409);
        return File(datei.Inhalt, "application/json", datei.Name);
    }

    [HttpPut("{person}/{jahr:int}/abschluss", Name = "CloseJahr")]
    public IActionResult Close(string person, int jahr) => Antwort(finanzamt.Schreibe(person, jahr));

    /// <summary>Öffnet das Jahr zum Berichtigen; die bisherige Fassung bleibt.</summary>
    [HttpPost("{person}/{jahr:int}/oeffnen", Name = "ReopenJahr")]
    public IActionResult Reopen(string person, int jahr, Oeffnungseingabe eingabe) => Antwort(finanzamt.Oeffne(person, jahr, eingabe.Grund));

    /// <summary>Vermerkt ein altes Jahr als verjährt oder nimmt den Vermerk zurück.</summary>
    [HttpPut("{person}/{jahr:int}/verjaehrung", Name = "SetVerjaehrung")]
    public IActionResult SetVerjaehrung(string person, int jahr, Verjaehrungseingabe eingabe) => Antwort(finanzamt.Verjaehre(person, jahr, eingabe.Verjaehrt));

    private IActionResult Antwort(string? fehler) => fehler is null ? NoContent() : Problem(title: fehler, statusCode: 400);
}
