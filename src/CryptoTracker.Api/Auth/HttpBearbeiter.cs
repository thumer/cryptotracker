using CryptoTracker.Application;

namespace CryptoTracker.Api.Auth;

/// <summary>Die angemeldete Person; ohne Person (Start, Abholen der Sicherung) ist es die Anwendung selbst.</summary>
internal sealed class HttpBearbeiter(IHttpContextAccessor zugriff) : IBearbeiterquelle
{
    public Bearbeiter Aktuell => zugriff.HttpContext?.User is { Identity.IsAuthenticated: true } person && person.FindUserId() is { } id
        ? new Bearbeiter(id, person.ToCurrentUser() is var p && string.IsNullOrWhiteSpace(p.DisplayName) ? p.Email : p.DisplayName)
        : Bearbeiter.System;
}
