using CryptoTracker.Application;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

public sealed record Vormerkungseingabe(Planauftrag? Auftrag, string? Notiz);

/// <summary>Einen Verkauf vorab durchrechnen. Hier wird nie etwas verkauft oder gebucht.</summary>
[ApiController]
[Route("api/planung")]
public sealed class PlanungController(IGrundlagenquelle quelle, TimeProvider uhr) : ControllerBase
{
    private const string Unvollstaendig = "Bitte Wallet und Coin auswählen.";

    [HttpPost("rechnen", Name = "CalculatePlan")]
    public ActionResult<Planantwort> Rechne(Planauftrag auftrag)
    {
        if (auftrag is not { Wallet: not null, Symbol: not null })
            return Problem(title: Unvollstaendig, statusCode: 400);
        var (antwort, fehler) = Planen.Berechne(quelle.Lade(), auftrag, uhr.GetUtcNow());
        return antwort is null ? Problem(title: fehler, statusCode: 400) : antwort;
    }

    [HttpGet("vormerkungen", Name = "ListVormerkungen")]
    public IReadOnlyList<Vormerkungsansicht> GetVormerkungen() => Planen.Vormerkungen(quelle.Lade());

    [HttpPost("vormerkungen", Name = "CreateVormerkung")]
    public IActionResult Merke(Vormerkungseingabe eingabe)
    {
        if (eingabe.Auftrag is not { Wallet: not null, Symbol: not null } auftrag)
            return Problem(title: Unvollstaendig, statusCode: 400);
        var (vormerkung, fehler) = Planen.Merke(quelle.Lade(), auftrag, eingabe.Notiz, uhr.GetUtcNow());
        if (vormerkung is null)
            return Problem(title: fehler, statusCode: 400);
        quelle.Aendere(b => b.Mit(vormerkung));
        return NoContent();
    }

    [HttpDelete("vormerkungen/{id}", Name = "DeleteVormerkung")]
    public IActionResult Verwerfe(string id)
    {
        if (quelle.Lade().Buch.Vormerkungen.All(v => v.Id != id))
            return NotFound();
        quelle.Aendere(b => b.OhneVormerkung(id));
        return NoContent();
    }
}
