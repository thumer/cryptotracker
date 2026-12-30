using CryptoTracker.Api.Auth;
using CryptoTracker.Api.Operations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoTracker.Api.Sicherung;

public sealed record Sicherungsmeldung(string? SetName, long DatabaseBytes);

/// <summary>
/// Was die NAS aufruft. Hier meldet sich als Einziges ein Gerät ohne Person an: mit einem Zugangsschlüssel, nur lesend, und alles
/// ist für einen Schlüssel verschlüsselt, den das Gerät nicht hat. Adressen und Feldnamen gibt das Abholprogramm der Buchhaltung vor.
/// </summary>
[Route("api/backup")]
[Authorize(Policy = AuthPolicies.Backup)]
public sealed class AbholController(Sicherungsdienst sicherung) : ApiController
{
    [HttpGet("plan", Name = "GetBackupPlan")]
    public IActionResult Plan() => sicherung.Einstellung.Schluessel is { } s
        ? Ok(new { appVersion = AppVersion.Current, serverTime = DateTimeOffset.UtcNow, keyId = s.Kennung, files = Array.Empty<object>() })
        : OhneSchluessel();

    [HttpGet("database", Name = "GetBackupDatabase")]
    public IActionResult Daten() => sicherung.Abzug() is { } datei ? File(datei, "application/octet-stream") : OhneSchluessel();

    [HttpPost("completed", Name = "ReportBackupCompleted")]
    public IActionResult Fertig(Sicherungsmeldung meldung) => sicherung.Melde(meldung.SetName, meldung.DatabaseBytes)
        ? NoContent()
        : Problem(title: "Die Meldung passt zu keiner Sicherung.", statusCode: 400);

    private ObjectResult OhneSchluessel() => Problem(
        title: "Sicherung nicht eingerichtet", detail: "Es ist noch kein Schlüssel für die Sicherung hinterlegt. Ohne ihn gibt die Anwendung nichts heraus.", statusCode: 409);
}
