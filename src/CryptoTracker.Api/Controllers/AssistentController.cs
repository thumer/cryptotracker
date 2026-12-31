using CryptoTracker.Application.Assistent;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

/// <param name="Gespraech">Leer beginnt ein neues.</param>
public sealed record Frageeingabe(string? Gespraech, string? Text);
public sealed record Verbindungsantwort(string Text);

/// <summary>Fragen an den Assistenten. Er liest nur; Gespräche sieht nur, wer sie begonnen hat.</summary>
[ApiController]
[Route("api/assistent")]
public sealed class AssistentController(Assistentdienst assistent, IHostApplicationLifetime anwendung) : ControllerBase
{
    [HttpGet(Name = "GetAssistent")]
    public Assistentlage Get() => assistent.Lage();

    [HttpGet("gespraeche/{id}", Name = "GetGespraech")]
    public ActionResult<Gespraech> GetGespraech(string id) => assistent.Zeige(id) is { } g ? g : NotFound();

    [HttpDelete("gespraeche/{id}", Name = "DeleteGespraech")]
    public IActionResult Loesche(string id)
    {
        assistent.Loesche(id);
        return NoContent();
    }

    /// <summary>Beantwortet eine Frage auch dann zu Ende, wenn die Person die Seite inzwischen verlässt.</summary>
    [HttpPost("fragen", Name = "AskAssistent")]
    public async Task<ActionResult<Gespraech>> Frage(Frageeingabe eingabe)
    {
        try
        {
            return await assistent.FrageAsync(eingabe.Gespraech, eingabe.Text, anwendung.ApplicationStopping);
        }
        catch (Assistentablehnung e)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: e.Message);
        }
    }

    /// <summary>Schickt dem Sprachmodell eine Probe ohne jeden Inhalt.</summary>
    [HttpPost("verbindung", Name = "CheckAssistent")]
    public async Task<Verbindungsantwort> PruefeVerbindung(CancellationToken abbruch) => new(await assistent.PruefeVerbindungAsync(abbruch));
}
