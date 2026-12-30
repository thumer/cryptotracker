using System.Net;
using System.Security.Cryptography.X509Certificates;
using CryptoTracker.Application;
using CryptoTracker.Infrastructure;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace CryptoTracker.Api.Sicherung;

public sealed record Sicherungsmeldung(string? SetName, long DatabaseBytes);

/// <summary>
/// Der einzige Teil, den man im Heimnetz erreicht. Er ist ein eigener Server mit nur drei Adressen: Die übrige Anwendung hat
/// noch keine Anmeldung und bleibt dadurch sicher auf diesem Rechner. Er läuft nur, solange es einen Zugang für die NAS gibt.
/// </summary>
public sealed class Abholdienst(Sicherungsdienst sicherung, IGrundlagenquelle grundlagen, IConfiguration einstellungen, ILogger<Abholdienst> log) : IHostedService
{
    private const string Bearer = "Bearer ";
    private readonly SemaphoreSlim _einer = new(1);
    private WebApplication? _server;

    public int Port { get; private set; } = einstellungen.GetValue("Sicherung:Port", Sicherungsdienst.Standardport);

    /// <summary>Warum gerade nichts abgeholt werden kann; sonst <c>null</c>.</summary>
    public string? Fehler { get; private set; }

    public Task StartAsync(CancellationToken abbruch) => StarteNeu(abbruch);

    public Task StopAsync(CancellationToken abbruch) => Beende(abbruch);

    /// <summary>Nach jeder Änderung am Zugang aufzurufen.</summary>
    public async Task StarteNeu(CancellationToken abbruch = default)
    {
        await _einer.WaitAsync(abbruch);
        try
        {
            await Beende(abbruch);
            Fehler = null;
            if (sicherung.Einstellung.Zugang is not { } zugang)
                return;
            // Erfundene Daten müssen nicht ins Heimnetz.
            var netz = einstellungen.GetValue("Sicherung:NurLokal", grundlagen.Lade().Beispiel) ? IPAddress.Loopback : IPAddress.Any;
            var server = Baue(netz, X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(zugang.Zertifikat), null));
            try
            {
                await server.StartAsync(abbruch);
                _server = server;
                Port = new Uri(server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()).Port;
            }
            catch (IOException e)
            {
                // Ein belegter Port darf nicht die ganze Anwendung verhindern.
                await server.DisposeAsync();
                Fehler = $"Der Anschluss {Port} ist belegt. Läuft der Cryptotracker schon einmal?";
                log.LogWarning(e, "Der Abholdienst konnte nicht starten.");
            }
        }
        finally
        {
            _einer.Release();
        }
    }

    private async Task Beende(CancellationToken abbruch)
    {
        if (_server is not { } server)
            return;
        _server = null;
        await server.StopAsync(abbruch);
        await server.DisposeAsync();
    }

    private WebApplication Baue(IPAddress netz, X509Certificate2 zertifikat)
    {
        var bau = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        bau.Services.AddRoutingCore();
        bau.WebHost.UseKestrelCore().ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 16 * 1024;
            k.Limits.MaxConcurrentConnections = 20;
            k.Listen(netz, Port, o => o.UseHttps(zertifikat));
        });
        var app = bau.Build();

        // Vor allem anderen, damit ohne Zugangsschlüssel auch niemand erfährt, welche Adressen es gibt.
        app.Use((context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var kopf = context.Request.Headers.Authorization.ToString();
            if (kopf.StartsWith(Bearer, StringComparison.OrdinalIgnoreCase) && sicherung.Gilt(kopf[Bearer.Length..].Trim()))
                return next(context);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        });

        // Adressen und Feldnamen gibt das Abholprogramm der Buchhaltung vor.
        app.MapGet("/api/backup/plan", () => sicherung.Einstellung.Schluessel is { } s
            ? Results.Json(new { appVersion = Sicherungsdienst.Version, serverTime = DateTimeOffset.UtcNow, keyId = s.Kennung, files = Array.Empty<object>() })
            : Results.StatusCode(StatusCodes.Status409Conflict));
        app.MapGet("/api/backup/database", () => sicherung.Abzug() is { } datei
            ? Results.Bytes(datei, "application/octet-stream")
            : Results.StatusCode(StatusCodes.Status409Conflict));
        app.MapPost("/api/backup/completed", (Sicherungsmeldung m) => sicherung.Melde(m.SetName, m.DatabaseBytes)
            ? Results.NoContent()
            : Results.StatusCode(StatusCodes.Status400BadRequest));
        return app;
    }
}
