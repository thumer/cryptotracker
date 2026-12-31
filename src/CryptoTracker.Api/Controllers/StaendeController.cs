using CryptoTracker.Application.Assistent;
using CryptoTracker.Application.Import;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

/// <param name="Bilder">Ob sich Mengen aus Bildern auslesen lassen.</param>
public sealed record Standuebersicht(bool Bilder, IReadOnlyList<Walletstaende> Wallets);
/// <param name="Mengen">Nur Coins, die nachgesehen wurden; null heißt, dass keine mehr da sind.</param>
public sealed record Standeingabe(string Wallet, DateOnly Tag, IReadOnlyList<Coinmenge>? Mengen, string? Notiz);
public sealed record Notizeingabe(string? Notiz);

/// <summary>Geprüfte Stände je Wallet: was wirklich da ist, verglichen mit dem, was die Anwendung rechnet.</summary>
[ApiController]
[Route("api/staende")]
[Importfehler]
public sealed class StaendeController(Standdienst staende, Bildleser bildleser) : ControllerBase
{
    private const long HoechstensBytes = 20_000_000;

    [HttpGet(Name = "GetStaende")]
    public Standuebersicht Get() => new(bildleser.Eingerichtet, staende.Uebersicht());

    /// <summary>Was die Anwendung für diesen Tag rechnet.</summary>
    [HttpGet("{wallet}/berechnet", Name = "GetBerechneterStand")]
    public IReadOnlyList<Coinmenge> Berechnet(string wallet, DateOnly tag) => staende.Berechnet(wallet, tag);

    [HttpPost(Name = "CreateStand")]
    public IActionResult Merke(Standeingabe eingabe)
    {
        staende.Merke(eingabe.Wallet, eingabe.Tag, eingabe.Mengen ?? [], eingabe.Notiz);
        return NoContent();
    }

    [HttpPut("{id}/notiz", Name = "SetStandnotiz")]
    public IActionResult SetzeNotiz(string id, Notizeingabe eingabe)
    {
        staende.SetzeNotiz(id, eingabe.Notiz);
        return NoContent();
    }

    [HttpDelete("{id}", Name = "DeleteStand")]
    public IActionResult Entferne(string id)
    {
        staende.Entferne(id);
        return NoContent();
    }

    /// <summary>Liest Coins und Mengen von Bildern ab. Gespeichert wird nichts, auch die Bilder nicht.</summary>
    [HttpPost("bilder", Name = "ReadStandbilder")]
    [RequestSizeLimit(HoechstensBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = HoechstensBytes)]
    public async Task<Bildergebnis> LiesBilder([FromForm] IFormFileCollection bilder, CancellationToken abbruch)
    {
        var inhalte = new List<byte[]>();
        foreach (var bild in bilder.Take(Bildleser.MeisteBilder + 1))
        {
            using var speicher = new MemoryStream();
            await bild.CopyToAsync(speicher, abbruch);
            inhalte.Add(speicher.ToArray());
        }
        return await bildleser.LiesAsync(inhalte, abbruch);
    }
}
