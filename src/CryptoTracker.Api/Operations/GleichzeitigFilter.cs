using CryptoTracker.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CryptoTracker.Api.Operations;

/// <summary>Wer auf einem überholten Stand speichert, bekommt 409 und einen Satz dazu. Gespeichert wurde dann nichts.</summary>
internal sealed class GleichzeitigFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not Gleichzeitigfehler)
            return;
        context.Result = new HttpResultAction(TypedResults.Problem(statusCode: StatusCodes.Status409Conflict,
            title: "Inzwischen geändert", detail: "Jemand anderer hat gerade etwas geändert. Bitte die Seite neu laden und es noch einmal versuchen."));
        context.ExceptionHandled = true;
    }
}
