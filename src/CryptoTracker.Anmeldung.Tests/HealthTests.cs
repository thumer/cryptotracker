using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CryptoTracker.Anmeldung.Tests;

public sealed class HealthTests : IClassFixture<HealthTests.Server>
{
    /// <summary>One running application for all tests of this class.</summary>
    public sealed class Server : IAsyncLifetime
    {
        public Task InitializeAsync() => StartAsync();

        public Task DisposeAsync() => StopAsync();
    }

    private sealed record HealthBody(string Status, string Version);

    private static ApiFactory s_demo = null!;

    private static async Task StartAsync()
    {
        s_demo = ApiFactory.Demo();
        await s_demo.InitializeAsync();
    }

    private static async Task StopAsync() => await s_demo.DisposeAsync();

    [Fact]
    public async Task Health_IsPublic_AndReportsOk()
    {
        using var client = s_demo.CreateClient();

        var body = await client.GetFromJsonAsync<HealthBody>("/api/health");

        Assert.IsNotNull(body);
        Assert.AreEqual("ok", body.Status);
        Assert.IsFalse(string.IsNullOrWhiteSpace(body.Version));
    }

    [Fact]
    public async Task Health_ReportsDegraded_WhenTheDatabaseDoesNotAnswer()
    {
        // Port 1 on localhost refuses connections immediately; no retry so the test stays fast.
        const string deadServer =
            "Server=tcp:127.0.0.1,1;Database=none;User Id=none;Password=none;Connect Timeout=1;ConnectRetryCount=0;TrustServerCertificate=true";
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(host => host.UseSetting("ConnectionStrings:Database", deadServer));
        using var client = factory.CreateClient();

        var body = await client.GetFromJsonAsync<HealthBody>("/api/health");

        Assert.AreEqual("degraded", body?.Status);
    }

    [Fact]
    public void Startup_Fails_WithoutDatabase()
    {
        using var factory = new WebApplicationFactory<Program>();

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.HasText(exception.Message, "No database is configured");
    }

    [Fact]
    public async Task DemoMode_SignsEveryoneInAsTheDemoUser()
    {
        using var client = s_demo.CreateClient();

        var session = await client.GetFromJsonAsync<SessionBody>("/api/auth/me");

        Assert.AreEqual("demo@example.invalid", session?.User.Email);
        Assert.IsTrue(session!.SecondFactorVerified);
    }

    /// <summary>The web app then offers neither accounts nor signing out.</summary>
    [Fact]
    public async Task DemoMode_IsReportedInTheSession()
    {
        using var client = s_demo.CreateClient();

        var session = await client.GetFromJsonAsync<SessionBody>("/api/auth/me");

        Assert.IsTrue(session!.DemoMode);
    }

    /// <summary>Every step of signing in is absent in demo mode and answers like any unknown path under /api.</summary>
    [Theory]
    [InlineData("POST", "/api/auth/login")]
    [InlineData("POST", "/api/auth/login/code")]
    [InlineData("POST", "/api/auth/password/options")]
    [InlineData("POST", "/api/auth/password/forgot")]
    [InlineData("POST", "/api/auth/password/set")]
    [InlineData("GET", "/api/auth/second-factor/setup")]
    [InlineData("POST", "/api/auth/second-factor/enable")]
    [InlineData("GET", "/api/auth/second-factor/recovery-codes")]
    [InlineData("POST", "/api/auth/passkey/options")]
    [InlineData("POST", "/api/auth/passkey/login")]
    [InlineData("GET", "/api/users")]
    [InlineData("PUT", "/api/account/password")]
    [InlineData("POST", "/api/account/passkeys/options")]
    [InlineData("GET", "/api/account/passkeys")]
    public async Task DemoMode_OffersNoWayToSignIn(string method, string path)
    {
        using var client = s_demo.CreateWebClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = method == "GET" ? null : JsonContent.Create(new { email = "a@example.invalid", password = "x" }),
        };

        using var response = await client.SendAsync(request);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual("Nicht gefunden", problem?.Title);
    }

    [Theory]
    [InlineData("Demo")]
    [InlineData("Lokal")]
    public void ModesWithoutAccounts_RefuseToStart_InProduction(string mode)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.UseEnvironment("Production").UseSetting("App:Mode", mode));

        Assert.HasText(Assert.Throws<InvalidOperationException>(() => factory.CreateClient()).Message, "Production");
    }

    [Theory]
    [InlineData("192.168.0.20", 403)]
    [InlineData("127.0.0.1", 200)]
    [InlineData("::1", 200)]
    public async Task ModesWithoutAccounts_AnswerOnlyThisComputer(string from, int expected)
    {
        var answer = await s_demo.Server.SendAsync(context =>
        {
            context.Request.Path = "/api/bestand";
            context.Request.Host = new("localhost");
            context.Connection.RemoteIpAddress = IPAddress.Parse(from);
        });

        Assert.AreEqual(expected, answer.Response.StatusCode);
    }

    [Fact]
    public async Task UnknownApiPath_Returns404_NotTheWebApp()
    {
        using var client = s_demo.CreateClient();

        using var response = await client.GetAsync("/api/does-not-exist");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
