using Microsoft.EntityFrameworkCore.Design;

namespace CryptoTracker.Infrastructure.Persistence;

/// <summary>
/// Used only by the EF Core command line tools (<c>dotnet ef migrations add ...</c>).
/// The connection comes from <c>CT_DESIGN_SQL</c> or defaults to a local development database.
/// </summary>
internal sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    private const string LocalDefault =
        @"Server=(localdb)\MSSQLLocalDB;Database=Cryptotracker_Dev;Integrated Security=true;TrustServerCertificate=true";

    public AppDbContext CreateDbContext(string[] args) =>
        StandaloneAppDbContext.Create(Environment.GetEnvironmentVariable("CT_DESIGN_SQL") ?? LocalDefault);
}
