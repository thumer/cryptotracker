using CryptoTracker.Api.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CryptoTracker.Tests;

/// <summary>Die Anwendung mit den erfundenen Beispieldaten: ohne Datenbank und automatisch angemeldet.</summary>
public sealed class Beispielanwendung : WebApplicationFactory<ZuordnungController>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("App:Mode", "Demo");
}
