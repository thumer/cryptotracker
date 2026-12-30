using CryptoTracker.Application;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

public sealed record Stand(bool Beispiel, IReadOnlyList<string> Personen, DateOnly? DatenBis);

[ApiController]
[Route("api")]
public sealed class BestandController(IGrundlagenquelle quelle, IKursquelle kurse) : ControllerBase
{
    /// <summary>Ob es eigene Daten sind und wie weit sie reichen.</summary>
    [HttpGet("stand", Name = "GetStand")]
    public Stand GetStand()
    {
        var grundlage = quelle.Lade();
        var tage = grundlage.Uebernahme.Vorgaenge.Select(v => Domain.Steuerregeln.Tag(v.Zeit)).ToList();
        return new Stand(grundlage.Beispiel, grundlage.Entscheidungen.Wallets.Select(w => w.Person).Distinct().ToList(), tage.Count == 0 ? null : tage.Max());
    }

    [HttpGet("bestand", Name = "GetBestand")]
    public async Task<Bestandsantwort> GetBestand(CancellationToken abbruch)
        => Bestandsauskunft.Erstelle(quelle.Lade(), await kurse.LadeAsync(abbruch));
}
