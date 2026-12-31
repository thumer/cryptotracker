using CryptoTracker.Application;
using CryptoTracker.Domain;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

[ApiController]
[Route("api/herkunft")]
public sealed class HerkunftController(IGrundlagenquelle quelle, IKursquelle kurse, TimeProvider uhr) : ControllerBase
{
    /// <summary>Der Weg genau der Coins, die heute in diesem Wallet liegen.</summary>
    [HttpGet("bestand", Name = "GetHerkunftBestand")]
    public async Task<ActionResult<Herkunftsantwort>> GetBestand(string wallet, string symbol, Topf? topf, CancellationToken abbruch)
        => Herkunftsauskunft.ZumBestand(quelle.Lade(), await kurse.LadeAsync(abbruch), wallet, symbol, topf, Steuerregeln.Tag(uhr.GetUtcNow())) is { } antwort
            ? antwort
            : NotFound();

    /// <summary>Jedes Wallet mit den Coins, die je darin lagen; auch solche, die heute leer sind.</summary>
    [HttpGet("wallets", Name = "GetHerkunftWallets")]
    public ActionResult<IReadOnlyList<Walletinhalt>> GetWallets() => Ok(Walletauskunft.Alle(quelle.Lade()));

    /// <summary>Was in dieses Wallet hineinging, was herauskam und was mit diesen Coins vom Kauf bis heute geschah.</summary>
    [HttpGet("wallet", Name = "GetHerkunftWallet")]
    public ActionResult<Walletantwort> GetWallet(string wallet, string symbol)
        => Walletauskunft.Erstelle(quelle.Lade(), wallet, symbol, Steuerregeln.Tag(uhr.GetUtcNow())) is { } antwort ? antwort : NotFound();

    /// <summary>Der Weg genau der Coins, die mit diesem Vorgang gegangen oder gekommen sind, und was bis heute aus ihnen wurde.</summary>
    [HttpGet("vorgang/{id}", Name = "GetHerkunftVorgang")]
    public ActionResult<Herkunftsantwort> GetVorgang(string id)
        => Herkunftsauskunft.ZumVorgang(quelle.Lade(), id, Steuerregeln.Tag(uhr.GetUtcNow())) is { } antwort ? antwort : NotFound();
}
