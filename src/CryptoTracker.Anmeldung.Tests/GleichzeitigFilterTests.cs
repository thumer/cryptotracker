using CryptoTracker.Api.Operations;
using CryptoTracker.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CryptoTracker.Anmeldung.Tests;

public sealed class GleichzeitigFilterTests
{
    private static ExceptionContext Kontext(Exception fehler) => new(new ActionContext(
        new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider() },
        new RouteData(), new ActionDescriptor()), []) { Exception = fehler };

    [Fact]
    public async Task EinUeberholterStand_Ergibt409()
    {
        var kontext = Kontext(new Gleichzeitigfehler("a"));

        new GleichzeitigFilter().OnException(kontext);
        await kontext.Result!.ExecuteResultAsync(kontext);

        kontext.ExceptionHandled.Should().BeTrue();
        kontext.HttpContext.Response.StatusCode.Should().Be(StatusCodes.Status409Conflict);
    }

    [Fact]
    public void JederAndereFehler_BleibtEinFehler()
    {
        var kontext = Kontext(new InvalidOperationException());

        new GleichzeitigFilter().OnException(kontext);

        kontext.Result.Should().BeNull();
        kontext.ExceptionHandled.Should().BeFalse();
    }
}
