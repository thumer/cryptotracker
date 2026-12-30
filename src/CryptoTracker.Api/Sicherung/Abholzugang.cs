using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace CryptoTracker.Api.Sicherung;

/// <summary>
/// Erkennt die NAS an ihrem Zugangsschlüssel („Authorization: Bearer“). Sie ist keine Person und kommt nur an die Adressen
/// zum Abholen der Sicherung.
/// </summary>
internal sealed class Abholzugang(IOptionsMonitor<AuthenticationSchemeOptions> optionen, ILoggerFactory protokoll, UrlEncoder encoder, Sicherungsdienst sicherung)
    : AuthenticationHandler<AuthenticationSchemeOptions>(optionen, protokoll, encoder)
{
    public const string Schema = "Abholzugang", Merkmal = "ct:backup";

    private const string Bearer = "Bearer ";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var kopf = Request.Headers.Authorization.ToString();
        if (!kopf.StartsWith(Bearer, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(AuthenticateResult.NoResult());
        if (!sicherung.Gilt(kopf[Bearer.Length..].Trim()))
            return Task.FromResult(AuthenticateResult.Fail("Unknown or revoked backup token."));
        var nas = new ClaimsIdentity([new Claim(Merkmal, "nas")], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(nas), Scheme.Name)));
    }
}
