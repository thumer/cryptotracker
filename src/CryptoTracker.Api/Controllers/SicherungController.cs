using CryptoTracker.Api.Sicherung;
using CryptoTracker.Application;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

public sealed record Schluesseleingabe(string? Pem);
public sealed record Zugangseingabe(string? Adresse);

public sealed record Schluesselzeile(string Kennung, DateTimeOffset Seit);
/// <param name="Fehler">Warum die NAS gerade nichts abholen kann.</param>
public sealed record Zugangszeile(string Adresse, int Port, DateTimeOffset Seit, string? Fehler);
public sealed record Laufzeile(DateTimeOffset Zeit, long Bytes, bool Lesbar);

/// <param name="Laeufe">Die letzten Sicherungen, die neueste zuerst.</param>
/// <param name="Adressen">Vorschläge für die Adresse dieses Rechners.</param>
public sealed record Sicherungsantwort(
    Sicherungslage Lage, Schluesselzeile? Schluessel, Zugangszeile? Zugang, IReadOnlyList<Laufzeile> Laeufe, DateTimeOffset LetzteAenderung, IReadOnlyList<string> Adressen);

/// <summary>Einrichten der Sicherung auf die NAS. Abgeholt wird nicht hier, sondern beim <see cref="Abholdienst"/>.</summary>
[ApiController]
[Route("api/sicherung")]
public sealed class SicherungController(Sicherungsdienst sicherung, Abholdienst abholdienst) : ControllerBase
{
    [HttpGet(Name = "GetSicherung")]
    public Sicherungsantwort Get()
    {
        var e = sicherung.Einstellung;
        return new Sicherungsantwort(
            sicherung.Lage,
            e.Schluessel is { } s ? new Schluesselzeile(s.Kennung, s.Seit) : null,
            e.Zugang is { } z ? new Zugangszeile(z.Adresse, abholdienst.Port, z.Seit, abholdienst.Fehler) : null,
            e.Laeufe.Reverse().Select(l => new Laufzeile(l.Zeit, l.Bytes, l.Kennung == e.Schluessel?.Kennung)).ToList(),
            sicherung.LetzteAenderung, Sicherungsdienst.Adressen());
    }

    [HttpPut("schluessel", Name = "SetSicherungsschluessel")]
    public IActionResult Schluessel(Schluesseleingabe eingabe)
        => sicherung.NimmSchluessel(eingabe.Pem) is { } fehler ? Problem(title: fehler, statusCode: 400) : NoContent();

    /// <summary>Die Dateien für die NAS. Der Zugangsschlüssel darin wird nur dieses eine Mal herausgegeben.</summary>
    [HttpPost("zugang", Name = "CreateSicherungszugang")]
    public async Task<IActionResult> LegeAn(Zugangseingabe eingabe)
    {
        var (dateien, fehler) = sicherung.LegeZugangAn(eingabe.Adresse, abholdienst.Port);
        if (dateien is null)
            return Problem(title: fehler, statusCode: 400);
        await abholdienst.StarteNeu();
        return File(dateien, "application/zip", "cryptotracker-nas.zip");
    }

    [HttpDelete("zugang", Name = "DeleteSicherungszugang")]
    public async Task<IActionResult> Sperre()
    {
        sicherung.SperreZugang();
        await abholdienst.StarteNeu();
        return NoContent();
    }
}
