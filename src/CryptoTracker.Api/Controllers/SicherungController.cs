using CryptoTracker.Api.Auth;
using CryptoTracker.Api.Sicherung;
using CryptoTracker.Application;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CryptoTracker.Api.Controllers;

public sealed record Schluesseleingabe(string? Pem);

public sealed record Schluesselzeile(string Kennung, DateTimeOffset Seit);
public sealed record Zugangszeile(DateTimeOffset Seit);
public sealed record Laufzeile(DateTimeOffset Zeit, long Bytes, bool Lesbar);

/// <param name="Laeufe">Die letzten Sicherungen, die neueste zuerst.</param>
/// <param name="Leer">Es gibt noch keine Daten; ein Paket lässt sich einspielen.</param>
public sealed record Sicherungsantwort(
    Sicherungslage Lage, Schluesselzeile? Schluessel, Zugangszeile? Zugang, IReadOnlyList<Laufzeile> Laeufe, DateTimeOffset LetzteAenderung, bool Leer);

/// <summary>Einrichten der Sicherung auf die NAS. Abgeholt wird nicht hier, sondern beim <see cref="AbholController"/>.</summary>
[Route("api/sicherung")]
public sealed class SicherungController(Sicherungsdienst sicherung, IOptions<AppOptions> optionen) : AdminApiController
{
    private const int HoechstensBytes = 50 * 1024 * 1024;

    [HttpGet(Name = "GetSicherung")]
    public Sicherungsantwort Get()
    {
        var e = sicherung.Einstellung;
        return new Sicherungsantwort(
            sicherung.Lage,
            e.Schluessel is { } s ? new Schluesselzeile(s.Kennung, s.Seit) : null,
            e.Zugang is { } z ? new Zugangszeile(z.Seit) : null,
            e.Laeufe.Reverse().Select(l => new Laufzeile(l.Zeit, l.Bytes, l.Kennung == e.Schluessel?.Kennung)).ToList(),
            sicherung.LetzteAenderung, sicherung.Leer);
    }

    [HttpPut("schluessel", Name = "SetSicherungsschluessel")]
    public IActionResult Schluessel(Schluesseleingabe eingabe) => Antwort(sicherung.NimmSchluessel(eingabe.Pem));

    /// <summary>Die Dateien für die NAS. Der Zugangsschlüssel darin wird nur dieses eine Mal herausgegeben.</summary>
    [HttpPost("zugang", Name = "CreateSicherungszugang")]
    public IActionResult LegeAn()
    {
        var (dateien, fehler) = sicherung.LegeZugangAn(HttpContext.PublicBaseUrl(optionen.Value));
        return dateien is null ? Antwort(fehler) : File(dateien, "application/zip", "cryptotracker-nas.zip");
    }

    [HttpDelete("zugang", Name = "DeleteSicherungszugang")]
    public IActionResult Sperre()
    {
        sicherung.SperreZugang();
        return NoContent();
    }

    /// <summary>Spielt ein Paket ein, das das Werkzeug „CryptoTracker.Sicherung“ geschrieben hat. Geht nur, solange es noch keine Daten gibt.</summary>
    [HttpPost("einspielen", Name = "RestoreSicherung")]
    [RequestSizeLimit(HoechstensBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = HoechstensBytes)]
    public async Task<IActionResult> SpieleEin(IFormFile? paket, CancellationToken abbruch)
    {
        if (paket is null)
            return Antwort("Bitte die Datei auswählen, die das Werkzeug geschrieben hat.");
        using var strom = new MemoryStream();
        await paket.CopyToAsync(strom, abbruch);
        return Antwort(sicherung.SpieleEin(strom.ToArray()));
    }

    private IActionResult Antwort(string? fehler) => fehler is null ? NoContent() : Problem(title: fehler, statusCode: 400);
}
