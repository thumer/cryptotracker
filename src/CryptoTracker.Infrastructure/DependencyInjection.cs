using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using CryptoTracker.Application;
using CryptoTracker.Application.Assistent;
using CryptoTracker.Application.Diagnostics;
using CryptoTracker.Application.Email;
using CryptoTracker.Application.Import;
using CryptoTracker.Infrastructure.Assistent;
using CryptoTracker.Infrastructure.Email;
using CryptoTracker.Infrastructure.Identity;
using CryptoTracker.Infrastructure.Import;
using CryptoTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CryptoTracker.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Echter Betrieb: Daten und Zugänge in der Datenbank, Leseschlüssel im Key Vault, E-Mails über Azure.</summary>
    public static IServiceCollection AddDatenbankbetrieb(this IServiceCollection services, IConfiguration configuration, bool requireSecureCookies)
    {
        var verbindung = configuration.GetConnectionString(AppDbContext.ConnectionStringName);
        if (string.IsNullOrWhiteSpace(verbindung))
            throw new InvalidOperationException("No database is configured. Set ConnectionStrings:Database; the launch profile 'datenbank' does.");

        services.AddDbContextFactory<AppDbContext>(o => o.UseAppSqlServer(verbindung));
        services.AddScoped<IDatabaseStatus, DatabaseStatus>();
        services.AddSingleton<IDateispeicher, Datenbankspeicher>();
        services.AddDatenablage(s => new Datenablage(s.GetRequiredService<IDateispeicher>()));
        if (configuration["KeyVault:Endpoint"] is { Length: > 0 } tresor)
            services.AddSingleton<IBoersenzugaenge>(_ => new KeyVaultZugaenge(new SecretClient(new Uri(tresor), new DefaultAzureCredential())));

        var email = configuration.GetSection(EmailOptions.SectionName);
        services.Configure<EmailOptions>(email);
        if (email.Get<EmailOptions>() is { IsConfigured: true })
            services.AddSingleton<IEmailSender, AcsEmailSender>();
        else
            services.AddSingleton<IEmailSender, LoggingEmailSender>();

        services.AddAppIdentity(requireSecureCookies);
        services.AddHostedService<InitialAdminSeeder>();
        return services.AddEchteKurse();
    }

    /// <summary>Ein Ordner auf diesem Rechner statt der Datenbank.</summary>
    public static IServiceCollection AddOrdnerbetrieb(this IServiceCollection services, string ordner)
    {
        var lokal = new LokalerOrdner(ordner);
        if (!lokal.Vorhanden)
            throw new InvalidOperationException("Im Datenordner fehlen daten.json oder entscheidungen.json.");
        return services.AddDatenablage(_ => lokal).AddEchteKurse();
    }

    /// <summary>Erfundene Daten im Speicher; auch die Börse ist erfunden.</summary>
    public static IServiceCollection AddBeispielbetrieb(this IServiceCollection services)
    {
        var beispiel = new Beispieldaten();
        services.AddSingleton<IGrundlagenquelle>(beispiel);
        services.AddSingleton<IKursquelle>(beispiel);
        services.AddSingleton<INachweisablage>(beispiel);
        services.AddSingleton<ISicherungsquelle>(beispiel);
        services.AddSingleton<IImportablage>(beispiel);
        services.AddSingleton<ITageskurse>(beispiel);
        services.AddSingleton<IBoersenzugaenge>(beispiel);
        services.AddSingleton<IAssistentablage>(beispiel);
        services.AddSingleton<IAssistentmodell, Beispielmodell>();
        return services.AddSingleton<Func<HttpMessageHandler>>(() => new Beispielboerse());
    }

    private static IServiceCollection AddDatenablage(this IServiceCollection services, Func<IServiceProvider, Datenablage> ablage)
    {
        services.AddSingleton(ablage);
        services.AddSingleton<IGrundlagenquelle>(s => s.GetRequiredService<Datenablage>());
        services.AddSingleton<INachweisablage>(s => s.GetRequiredService<Datenablage>());
        services.AddSingleton<ISicherungsquelle>(s => s.GetRequiredService<Datenablage>());
        services.AddSingleton<IImportablage>(s => s.GetRequiredService<Datenablage>());
        services.AddSingleton<IAssistentablage>(s => s.GetRequiredService<Datenablage>());
        services.AddSingleton<IAssistentmodell>(s => new FoundryModell(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan },
            new DefaultAzureCredential(), s.GetRequiredService<IConfiguration>().GetSection(FoundryOptions.SectionName).Get<FoundryOptions>() ?? new FoundryOptions(),
            s.GetRequiredService<ILogger<FoundryModell>>()));
        return services.AddSingleton<IBoersenzugaenge>(s => s.GetRequiredService<Datenablage>());
    }

    private static IServiceCollection AddEchteKurse(this IServiceCollection services)
    {
        services.AddSingleton<Func<HttpMessageHandler>>(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AllowAutoRedirect = false });
        services.AddSingleton(s => new Binancekurse(new HttpClient(), s.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IKursquelle>(s => new ErgaenzteKurse(s.GetRequiredService<Binancekurse>(), new HttpClient(), s.GetRequiredService<TimeProvider>()));
        return services.AddSingleton<ITageskurse>(s => s.GetRequiredService<Binancekurse>());
    }

    /// <summary>
    /// The one place that configures SQL Server access, shared by the application,
    /// the migrator and the design-time tools.
    /// </summary>
    public static DbContextOptionsBuilder UseAppSqlServer(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(LocalDbConnection.Resolve(connectionString), sql => sql.EnableRetryOnFailure());
}
