using CryptoTracker.Application;
using CryptoTracker.Application.Import;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

[ApiController]
[Route("api")]
public sealed class VorgaengeController(IGrundlagenquelle quelle, IKursquelle kurse, IImportablage ablage) : ControllerBase
{
    [HttpGet("vorgaenge", Name = "GetVorgaenge")]
    public IReadOnlyList<Vorgangszeile> GetVorgaenge() => Vorgangsliste.Erstelle(quelle.Lade());

    [HttpGet("klaerung", Name = "GetKlaerung")]
    public async Task<Klaerungsantwort> GetKlaerung(CancellationToken abbruch) => Klaerung.Erstelle(quelle.Lade(), await kurse.LadeAsync(abbruch), ablage.Importbuch(), ablage.Zeilen());
}
