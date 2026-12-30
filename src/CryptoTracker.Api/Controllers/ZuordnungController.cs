using CryptoTracker.Application;
using CryptoTracker.Domain;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

public sealed record Zuordnungseingabe(IReadOnlyList<Zuordnung>? Teile, bool AltbestandFreigegeben = false, string? Begruendung = null);

/// <summary>Welche Coins bei einem Vorgang gegangen sind, der schon geschehen ist.</summary>
[ApiController]
[Route("api/zuordnung/{id}")]
public sealed class ZuordnungController(IGrundlagenquelle quelle, TimeProvider uhr) : ControllerBase
{
    [HttpGet(Name = "GetZuordnung")]
    public ActionResult<Zuordnungsantwort> Get(string id) => Zuordnen.Zeige(quelle.Lade(), id) is { } antwort ? antwort : NotFound();

    /// <summary>Was die Auswahl ändern würde; gespeichert wird nichts.</summary>
    [HttpPost("probe", Name = "PreviewZuordnung")]
    public ActionResult<Wirkung> Probe(string id, Zuordnungseingabe eingabe)
    {
        var grundlage = quelle.Lade();
        // Gezeigt wird die Wirkung auch vor der Freigabe; gespeichert wird ohne sie nichts.
        var (teile, fehler) = Zuordnen.Pruefe(grundlage, id, eingabe.Teile ?? [], altbestandFreigegeben: true);
        return fehler is null ? Zuordnen.Berechne(grundlage, id, teile) : Problem(title: fehler, statusCode: 400);
    }

    [HttpPut(Name = "SaveZuordnung")]
    public IActionResult Put(string id, Zuordnungseingabe eingabe)
    {
        var (eintrag, fehler) = Zuordnen.Entscheide(quelle.Lade(), id, eingabe.Teile ?? [], eingabe.AltbestandFreigegeben, eingabe.Begruendung, uhr.GetUtcNow());
        if (eintrag is null)
            return Problem(title: fehler, statusCode: 400);
        quelle.Aendere(b => b.Mit(eintrag));
        return NoContent();
    }

    /// <summary>Zurück zur Standardregel; die frühere Entscheidung bleibt im Verlauf.</summary>
    [HttpDelete(Name = "ResetZuordnung")]
    public IActionResult Delete(string id)
    {
        var grundlage = quelle.Lade();
        if (grundlage.Buch.Gueltig(id) is null)
            return NotFound();
        var (eintrag, fehler) = Zuordnen.Hebeauf(grundlage, id, uhr.GetUtcNow());
        if (eintrag is null)
            return Problem(title: fehler, statusCode: 400);
        quelle.Aendere(b => b.Mit(eintrag));
        return NoContent();
    }
}
