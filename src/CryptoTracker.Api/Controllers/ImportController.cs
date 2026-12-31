using CryptoTracker.Api.Import;
using CryptoTracker.Application;
using CryptoTracker.Application.Import;
using CryptoTracker.Domain;
using CryptoTracker.Domain.Uebernahme;
using CryptoTracker.Infrastructure.Import;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Controllers;

/// <param name="Bis">Tag der letzten Zeile; <c>null</c>, wenn es noch keine gibt.</param>
/// <param name="Boerse">Name der Börse, wenn sich das Konto direkt abrufen lässt; sonst <c>null</c>.</param>
public sealed record Importwallet(string Name, string Anzeige, string Person, DateOnly? Bis, string? Boerse);
public sealed record Importeintrag(string Id, DateTimeOffset Zeit, string Walletname, string Person, string Quelle, IReadOnlyList<string> Dateien, int Zeilen, DateOnly Von, DateOnly Bis);
/// <param name="Importe">Der neueste zuerst.</param>
public sealed record Importuebersicht(IReadOnlyList<Importwallet> Wallets, IReadOnlyList<string> Personen, IReadOnlyList<Importeintrag> Importe);

/// <param name="Ab">Vorschlag, ab wann geholt werden soll.</param>
public sealed record Boersenlage(DateTimeOffset? SchluesselSeit, DateOnly Ab, Abruflauf? Lauf);

public sealed record Walleteingabe(string? Name, string? Person);
/// <param name="Vollstaendig">Aus diesem Zeitraum ist alles dabei; ohne Angabe bleibt es offen.</param>
public sealed record Speichereingabe(IReadOnlyList<int>? Zeilen, Zeitraum? Vollstaendig);
public sealed record Zeitraumeingabe(string Wallet, DateOnly Von, DateOnly Bis);
public sealed record Listeneingabe(bool Vorhanden);
public sealed record Schluesselpaareingabe(string? Schluessel, string? Geheimnis);
public sealed record Abrufeingabe(DateOnly Ab);
/// <param name="Menge">Was bei dem Handel wirklich weggegangen ist; ohne Angabe gilt wieder die Liste.</param>
public sealed record Berichtigungseingabe(decimal? Menge, string? Grund);
public sealed record Frageneingabe(string? Titel, bool Erledigt);
public sealed record Einordnungseingabe(Einstufung? Einstufung, string? Gegenwallet);

/// <summary>Neue Bewegungen aus Dateien oder direkt von der Börse. Gespeichert wird nur, was in der Vorschau bestätigt wurde.</summary>
[ApiController]
[Route("api/import")]
[Importfehler]
public sealed class ImportController(IGrundlagenquelle quelle, IImportablage ablage, IDateileser leser, Importdienst import, Boersenabruf abruf) : ControllerBase
{
    private const int HoechstensDateien = 30;
    private const long HoechstensBytes = 40_000_000;

    [HttpGet(Name = "GetImport")]
    public Importuebersicht Get()
    {
        var e = quelle.Lade().Entscheidungen;
        var namen = new Walletnamen(e);
        var bis = ablage.Zeilen() is var z ? z.Handel.Select(h => (h.Wallet, h.Zeit)).Concat(z.Transaktionen.Select(t => (t.Wallet, t.Zeit)))
            .GroupBy(x => x.Wallet).ToDictionary(g => g.Key, g => Steuerregeln.Tag(g.Max(x => x.Zeit))) : [];
        return new Importuebersicht(
            e.Wallets.Select(w => new Importwallet(w.Name, namen.Name(w.Name), w.Person, bis.TryGetValue(w.Name, out var tag) ? tag : null, Boersen.Erkenne(namen.Name(w.Name))?.Name())).ToList(),
            e.Wallets.Select(w => w.Person).Distinct().ToList(),
            ablage.Importbuch().Importe.Reverse().Select(i =>
            {
                var tage = i.Handel.Select(h => h.Zeit).Concat(i.Transaktionen.Select(t => t.Zeit)).Select(Steuerregeln.Tag).ToList();
                return new Importeintrag(i.Id, i.Zeit, namen.Name(i.Wallet), namen.Person(i.Wallet), i.Quelle, i.Dateien.Select(d => d.Name).ToList(), tage.Count, tage.Min(), tage.Max());
            }).ToList());
    }

    [HttpPost("wallets", Name = "CreateWallet")]
    public string LegeWalletAn(Walleteingabe eingabe) => import.LegeWalletAn(eingabe.Name, eingabe.Person);

    /// <summary>Liest die Dateien und vergleicht sie mit dem Bestand; gespeichert wird noch nichts.</summary>
    [HttpPost("vorschau", Name = "CreateImportvorschau")]
    [RequestSizeLimit(HoechstensBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = HoechstensBytes)]
    public async Task<Importvorschau> Pruefe([FromForm] string wallet, [FromForm] IFormFileCollection dateien, CancellationToken abbruch)
    {
        if (dateien.Count is 0 or > HoechstensDateien)
            throw new Importablehnung($"Bitte zwischen einer und {HoechstensDateien} Dateien auswählen.");
        var originale = new List<Abzugsdatei>();
        foreach (var datei in dateien)
        {
            using var speicher = new MemoryStream();
            await datei.CopyToAsync(speicher, abbruch);
            originale.Add(new Abzugsdatei(Path.GetFileName(datei.FileName), speicher.ToArray()));
        }
        return import.Pruefe(wallet, originale.Select(o => leser.Lies(o.Name, o.Inhalt)).ToList(), originale);
    }

    [HttpPost("vorschau/{id}", Name = "SaveImport")]
    public Task<Importergebnis> Speichere(string id, Speichereingabe eingabe, CancellationToken abbruch)
        => import.SpeichereAsync(id, (eingabe.Zeilen ?? []).ToHashSet(), abbruch, eingabe.Vollstaendig);

    /// <summary>Eine einzelne Bewegung, für die es keine Liste gibt.</summary>
    [HttpPost("eintraege", Name = "CreateEigeneintrag")]
    public Task<Importergebnis> TrageEin(Eigeneintrag eintrag, CancellationToken abbruch) => import.TrageEinAsync(eintrag, abbruch);

    /// <summary>Welche Zeiträume je Wallet vollständig eingelesen sind und wo etwas fehlt.</summary>
    [HttpGet("zeitraeume", Name = "GetZeitraeume")]
    public Abdeckung GetZeitraeume() => import.Abdeckung();

    [HttpPost("zeitraeume", Name = "CreateZeitraum")]
    public IActionResult MerkeZeitraum(Zeitraumeingabe eingabe)
    {
        import.MerkeZeitraum(eingabe.Wallet, new Zeitraum(eingabe.Von, eingabe.Bis));
        return NoContent();
    }

    [HttpDelete("zeitraeume/{id}", Name = "DeleteZeitraum")]
    public IActionResult EntferneZeitraum(string id)
    {
        import.EntferneZeitraum(id);
        return NoContent();
    }

    /// <summary>Legt fest, ob es für ein Wallet überhaupt etwas zum Einlesen gibt.</summary>
    [HttpPut("wallets/{wallet}/liste", Name = "SetWalletliste")]
    public IActionResult SetzeListe(string wallet, Listeneingabe eingabe)
    {
        import.SetzeListe(wallet, eingabe.Vorhanden);
        return NoContent();
    }

    [HttpDelete("{id}", Name = "DeleteImport")]
    public IActionResult Verwirf(string id)
    {
        import.Verwirf(id);
        return NoContent();
    }

    /// <summary>Holt Tageskurse nach, die beim Speichern nicht zu bekommen waren.</summary>
    [HttpPost("kurse", Name = "LoadTageskurse")]
    public Task<int> HoleKurse(CancellationToken abbruch) => import.HoleKurseAsync([], abbruch);

    [HttpPut("einordnung/{vorgangId}", Name = "SetEinordnung")]
    public async Task<IActionResult> OrdneEin(string vorgangId, Einordnungseingabe eingabe, CancellationToken abbruch)
    {
        await import.OrdneEinAsync(vorgangId, eingabe.Einstufung, eingabe.Gegenwallet, abbruch);
        return NoContent();
    }

    [HttpPut("berichtigung/{vorgangId}", Name = "SetBerichtigung")]
    public async Task<IActionResult> Berichtige(string vorgangId, Berichtigungseingabe eingabe, CancellationToken abbruch)
    {
        await import.BerichtigeAsync(vorgangId, eingabe.Menge, eingabe.Grund, abbruch);
        return NoContent();
    }

    [HttpPut("frage", Name = "SetFrage")]
    public IActionResult SetzeFrage(Frageneingabe eingabe)
    {
        import.SetzeFrage(eingabe.Titel, eingabe.Erledigt);
        return NoContent();
    }

    [HttpGet("boerse/{wallet}", Name = "GetBoerse")]
    public Boersenlage GetBoerse(string wallet)
    {
        var boerse = Boerse(wallet);
        return new Boersenlage(abruf.Zugang(wallet)?.Seit, abruf.AbTag(boerse, wallet), abruf.Lauf is { } l && l.Wallet == wallet ? l : null);
    }

    [HttpPut("boerse/{wallet}/schluessel", Name = "SetBoersenschluessel")]
    public async Task<IActionResult> Merke(string wallet, Schluesselpaareingabe eingabe, CancellationToken abbruch)
    {
        await abruf.MerkeAsync(Boerse(wallet), wallet, eingabe.Schluessel, eingabe.Geheimnis, abbruch);
        return NoContent();
    }

    [HttpDelete("boerse/{wallet}/schluessel", Name = "DeleteBoersenschluessel")]
    public IActionResult Entferne(string wallet)
    {
        Boerse(wallet);
        abruf.Entferne(wallet);
        return NoContent();
    }

    [HttpPost("boerse/{wallet}/abruf", Name = "StartBoersenabruf")]
    public IActionResult Starte(string wallet, Abrufeingabe eingabe)
    {
        abruf.Starte(Boerse(wallet), wallet, eingabe.Ab);
        return NoContent();
    }

    [HttpDelete("boerse/{wallet}/abruf", Name = "StopBoersenabruf")]
    public IActionResult BrichAb(string wallet)
    {
        Boerse(wallet);
        abruf.BrichAb();
        return NoContent();
    }

    private Boerse Boerse(string wallet)
    {
        var e = quelle.Lade().Entscheidungen;
        return e.Wallets.Any(w => w.Name == wallet) && Boersen.Erkenne(new Walletnamen(e).Name(wallet)) is { } boerse
            ? boerse : throw new Importablehnung("Dieses Wallet lässt sich nicht direkt abrufen. Das geht nur bei Binance, bitcoin.de und Bitpanda.");
    }
}

/// <summary>Was die Person beheben kann, kommt als Satz zurück und nicht als Fehler der Anwendung.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class ImportfehlerAttribute : Microsoft.AspNetCore.Mvc.Filters.ExceptionFilterAttribute
{
    public override void OnException(Microsoft.AspNetCore.Mvc.Filters.ExceptionContext context)
    {
        if (context.Exception is Importablehnung or NichtLesbar or Boersenfehler)
            context.Result = new ObjectResult(new ProblemDetails { Title = context.Exception.Message, Status = 400 }) { StatusCode = 400 };
    }
}
