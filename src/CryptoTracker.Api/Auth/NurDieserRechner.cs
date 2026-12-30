using System.Net;

namespace CryptoTracker.Api.Auth;

/// <summary>Ohne Anmeldung darf die Anwendung nur auf dem Rechner erreichbar sein, auf dem sie läuft, egal wie sie gestartet wurde.</summary>
internal static class NurDieserRechner
{
    public static IApplicationBuilder UseNurDieserRechner(this IApplicationBuilder app) => app.Use((context, next) =>
        context.Connection.RemoteIpAddress is { } von && !IPAddress.IsLoopback(von)
            ? TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Ohne Anmeldung ist der Cryptotracker nur auf dem eigenen Rechner erreichbar.").ExecuteAsync(context)
            : next(context));
}
