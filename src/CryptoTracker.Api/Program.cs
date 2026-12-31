using CryptoTracker.Api.Auth;
using CryptoTracker.Api.Import;
using CryptoTracker.Api.Operations;
using CryptoTracker.Api.Sicherung;
using CryptoTracker.Application;
using CryptoTracker.Application.Assistent;
using CryptoTracker.Application.Identity;
using CryptoTracker.Application.Import;
using CryptoTracker.Infrastructure;
using CryptoTracker.Infrastructure.Identity;
using CryptoTracker.Infrastructure.Import;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Identity;

// Aufbau und Anmeldung sind dieselben wie in der Buchhaltung.
var builder = WebApplication.CreateBuilder(args);

var appOptions = builder.Configuration.GetSection(AppOptions.SectionName).Get<AppOptions>() ?? new AppOptions();
var mitAnmeldung = appOptions.Mode == OperatingMode.Normal;
if (!mitAnmeldung && builder.Environment.IsProduction())
    throw new InvalidOperationException("Without accounts everyone is signed in automatically; such a mode must not run in the Production environment.");

// Anfragen sind klein; was Dateien annimmt, erhöht die Grenze für sich.
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = 1024 * 1024);

builder.Services.AddTelemetry(builder.Configuration);
builder.Services.AddHsts(hsts => hsts.MaxAge = TimeSpan.FromDays(365));
builder.Services.AddProblemDetails(problems => problems.CustomizeProblemDetails = ErrorResponses.Customize);
builder.Services.AddApiControllers();
builder.Services.AddOptions<AppOptions>().Bind(builder.Configuration.GetSection(AppOptions.SectionName));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IBearbeiterquelle, HttpBearbeiter>();
builder.Services.AddSingleton<INachweisschreiber, Nachweisschreiber>();
builder.Services.AddSingleton<Finanzamt>();
builder.Services.AddSingleton<IDateileser, Dateileser>();
builder.Services.AddSingleton<Importdienst>();
builder.Services.AddSingleton<Standdienst>();
builder.Services.AddSingleton<Boersenabruf>();
builder.Services.AddSingleton<Sicherungsdienst>();
builder.Services.AddSingleton(builder.Configuration.GetSection("Assistent:Kosten").Get<Assistentkosten>() ?? new Assistentkosten());
builder.Services.AddSingleton<Assistentwerkzeuge>();
builder.Services.AddSingleton<Assistentdienst>();
builder.Services.AddSingleton<Bildleser>();

if (mitAnmeldung)
{
    builder.Services.AddDatenbankbetrieb(builder.Configuration, requireSecureCookies: !builder.Environment.IsDevelopment());
}
else
{
    if (appOptions.Mode == OperatingMode.Demo)
        builder.Services.AddBeispielbetrieb();
    else
        builder.Services.AddOrdnerbetrieb(Path.GetFullPath(builder.Configuration["Daten:Ordner"] ?? throw new InvalidOperationException("Set Daten:Ordner."), builder.Environment.ContentRootPath));
    builder.Services.AddDemoAuthentication();
    builder.Services.RemoveSignInSteps();
    builder.Services.Configure<HostFilteringOptions>(o => o.AllowedHosts = ["localhost", "127.0.0.1"]);
}

// A passkey is bound to the domain it was created for. In production that domain comes from
// the configured address, never from request headers; locally the request's host is used.
if (Uri.TryCreate(appOptions.PublicUrl, UriKind.Absolute, out var publicUrl))
{
    builder.Services.Configure<IdentityPasskeyOptions>(options => options.ServerDomain = publicUrl.Host);
}

// Data is only served to sessions that presented a second factor. That is the fallback for
// every endpoint; the few exceptions (health, sign-in, setting up the second factor) say so explicitly.
var fullSession = new AuthorizationPolicyBuilder()
    .RequireAuthenticatedUser()
    .RequireClaim(IdentitySetup.AuthenticationMethodClaim, IdentitySetup.MultiFactor)
    .Build();
builder.Services.AddAuthorizationBuilder()
    .SetDefaultPolicy(fullSession)
    .SetFallbackPolicy(fullSession)
    .AddPolicy(AuthPolicies.AnySession, policy => policy.RequireAuthenticatedUser())
    .AddPolicy(AuthPolicies.Admin, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(IdentitySetup.AuthenticationMethodClaim, IdentitySetup.MultiFactor)
        .RequireClaim(AppClaimTypes.IsAdmin, "true"))
    .AddPolicy(AuthPolicies.Backup, policy => policy
        .AddAuthenticationSchemes(Abholzugang.Schema)
        .RequireClaim(Abholzugang.Merkmal));

// The token of the device that fetches backups; an addition to, never a replacement for, the sign-in of people.
builder.Services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, Abholzugang>(Abholzugang.Schema, null);

builder.Services.AddAuthRateLimit(appOptions.AuthRequestsPerMinute);

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    // Unexpected errors answer with a neutral message; details go to the log only.
    app.UseExceptionHandler();
    app.UseHsts();
    app.UseHttpsRedirection();
}

if (!mitAnmeldung)
    app.UseNurDieserRechner();
app.UseSecurityHeaders();

// Answers without a body (wrong method, wrong content type) still say in a uniform way what happened.
app.UseStatusCodePages();

app.UseDefaultFiles();
app.UseStaticFiles(WebAppFiles.Options);

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// After authorization, so that a request without a session first learns that it has to sign in.
app.UseWebClientHeaderCheck();

app.MapControllers();

// Unknown API paths return 404 instead of the web app.
app.MapGroup("/api").MapFallback(() => Results.Problem(statusCode: StatusCodes.Status404NotFound)).AllowAnonymous();

// Every other path belongs to the web app (client-side routing).
app.MapFallbackToFile("index.html", WebAppFiles.Options).AllowAnonymous();

app.Run();

/// <summary>Entry point, visible to the integration tests.</summary>
public partial class Program;
