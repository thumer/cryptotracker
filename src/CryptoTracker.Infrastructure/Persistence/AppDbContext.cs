using CryptoTracker.Application.Identity;
using CryptoTracker.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CryptoTracker.Infrastructure.Persistence;

/// <summary>Anmeldung (Schema <c>auth</c>) und Daten (Schema <c>core</c>).</summary>
/// <remarks>
/// The Identity part of the model depends on the Identity options (schema version) that the
/// context finds through its application service provider. Inside the web application that is
/// the normal container. Everywhere else create the context with
/// <see cref="StandaloneAppDbContext.Create"/>, otherwise the model silently lacks the passkey table.
/// </remarks>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityUserContext<AppUser, Guid>(options)
{
    public const string ConnectionStringName = "Database";

    /// <summary>Verhindert in der Datenbank, dass eine Fassung geändert oder gelöscht wird.</summary>
    public const string NurAnfuegen = "Dateien_NurAnfuegen";

    private const string AuthSchema = "auth";
    private const string CoreSchema = "core";

    public DbSet<Dateifassung> Dateien => Set<Dateifassung>();

    public DbSet<Einstellungszeile> Einstellungen => Set<Einstellungszeile>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AppUser>(user =>
        {
            user.ToTable("Users", AuthSchema);
            user.Property(u => u.DisplayName).HasMaxLength(AppUser.DisplayNameMaxLength);
            user.Property(u => u.SecondEmail).HasMaxLength(UserRules.EmailMaxLength);
        });
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims", AuthSchema);
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins", AuthSchema);
        builder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens", AuthSchema);

        // Only present from Identity schema version 3 on; see the remarks on this class.
        if (builder.Model.FindEntityType(typeof(IdentityUserPasskey<Guid>)) is not null)
        {
            builder.Entity<IdentityUserPasskey<Guid>>().ToTable("UserPasskeys", AuthSchema);
        }

        builder.Entity<Dateifassung>(datei =>
        {
            datei.ToTable("Dateien", CoreSchema, t => t.HasTrigger(NurAnfuegen));
            datei.Property(d => d.Name).HasMaxLength(Dateifassung.NameLaenge);
            datei.Property(d => d.Sha256).HasMaxLength(64);
            datei.Property(d => d.Benutzer).HasMaxLength(UserRules.EmailMaxLength);
            datei.HasIndex(d => new { d.Name, d.Nummer }).IsUnique().IncludeProperties(d => new { d.Zeit, d.Sha256 });
        });
        builder.Entity<Einstellungszeile>(zeile =>
        {
            zeile.ToTable("Einstellungen", CoreSchema);
            zeile.HasKey(e => e.Name);
            zeile.Property(e => e.Name).HasMaxLength(100);
        });
    }
}
