using System.Text.Json.Serialization;
using CryptoTracker.Api.Sicherung;
using CryptoTracker.Application;
using CryptoTracker.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<INachweisschreiber, Nachweisschreiber>();
builder.Services.AddSingleton<Finanzamt>();
builder.Services.AddSingleton<Sicherungsdienst>();
builder.Services.AddSingleton<Abholdienst>();
builder.Services.AddHostedService(s => s.GetRequiredService<Abholdienst>());

// Ohne Ordner laufen erfundene Beispieldaten; die eigenen Daten muss man ausdrücklich angeben.
if (builder.Configuration["Daten:Ordner"] is { Length: > 0 } ordner)
{
    var lokal = new LokalerOrdner(Path.GetFullPath(ordner, builder.Environment.ContentRootPath));
    if (!lokal.Vorhanden)
        throw new InvalidOperationException("Im Datenordner fehlen daten.json oder entscheidungen.json. Zuerst das Übernahmewerkzeug laufen lassen.");
    builder.Services.AddSingleton<IGrundlagenquelle>(lokal);
    builder.Services.AddSingleton<INachweisablage>(lokal);
    builder.Services.AddSingleton<ISicherungsquelle>(lokal);
    builder.Services.AddSingleton<IKursquelle>(s => new Binancekurse(new HttpClient(), s.GetRequiredService<TimeProvider>()));
}
else
{
    var beispiel = new Beispieldaten();
    builder.Services.AddSingleton<IGrundlagenquelle>(beispiel);
    builder.Services.AddSingleton<IKursquelle>(beispiel);
    builder.Services.AddSingleton<INachweisablage>(beispiel);
    builder.Services.AddSingleton<ISicherungsquelle>(beispiel);
}

var app = builder.Build();

app.Use((context, next) =>
{
    var kopf = context.Response.Headers;
    kopf.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    kopf.XContentTypeOptions = "nosniff";
    kopf["Referrer-Policy"] = "no-referrer";
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        kopf.CacheControl = "no-store";
        // Eine fremde Seite im selben Browser kann diesen Kopf nicht mitschicken und deshalb hier nichts ändern.
        if (!HttpMethods.IsGet(context.Request.Method) && !context.Request.Headers.ContainsKey("X-Cryptotracker"))
            return Results.Problem(statusCode: 403, title: "Diese Anfrage kommt nicht aus dem Cryptotracker.").ExecuteAsync(context);
    }
    return next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();
app.MapFallback("/api/{**rest}", () => Results.Problem(statusCode: 404, title: "Das gibt es nicht."));
app.MapFallbackToFile("index.html");
app.Run();

public partial class Program;
