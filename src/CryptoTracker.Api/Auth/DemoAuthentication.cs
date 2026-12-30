using System.Security.Claims;
using System.Text.Encodings.Web;
using CryptoTracker.Application.Identity;
using CryptoTracker.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace CryptoTracker.Api.Auth;

/// <summary>
/// For the modes without accounts: every request is treated as coming from one fictitious user. Startup refuses
/// these modes in the Production environment, and requests from other computers are refused (<see cref="NurDieserRechner"/>).
/// </summary>
internal sealed class DemoAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder), IAuthenticationSignOutHandler
{
    public const string SchemeName = "Demo";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, DemoUser.Id.ToString()),
                new Claim(ClaimTypes.Email, DemoUser.Email),
                new Claim(AppClaimTypes.DisplayName, DemoUser.DisplayName),
                new Claim(AppClaimTypes.IsAdmin, "true"),
                new Claim(IdentitySetup.AuthenticationMethodClaim, IdentitySetup.MultiFactor),
            ],
            SchemeName);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    // "Sign out" has no meaning in demo mode; the next request is signed in again. Without this,
    // the logout endpoint fails, because this scheme is also the default sign-out scheme.
    public Task SignOutAsync(AuthenticationProperties? properties) => Task.CompletedTask;

    // Every request is signed in, so there is never anything to ask for.
    protected override Task HandleChallengeAsync(AuthenticationProperties properties) => Task.CompletedTask;
}

internal static class DemoAuthenticationExtensions
{
    /// <summary>Replaces the sign-in of people by the automatic one.</summary>
    public static IServiceCollection AddDemoAuthentication(this IServiceCollection services)
    {
        services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = DemoAuthenticationHandler.SchemeName;
                options.DefaultSignOutScheme = DemoAuthenticationHandler.SchemeName;
            })
            .AddScheme<AuthenticationSchemeOptions, DemoAuthenticationHandler>(DemoAuthenticationHandler.SchemeName, null);
        return services;
    }
}
