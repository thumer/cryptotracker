using CryptoTracker.Api.Auth;
using CryptoTracker.Application.Identity;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CryptoTracker.Api;

/// <summary>
/// The administrator right in the session can be a few minutes old. Before anything is done to
/// other users it is checked against the database, so that a withdrawn right ends at once.
/// Applied together with the policy <see cref="AuthPolicies.Admin"/> by <see cref="AdminApiController"/>;
/// as a resource filter it runs before the request body is read. Without accounts there is nothing to check.
/// </summary>
internal sealed class ActiveAdminFilter(IUserAdministrationService? administration = null) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (administration is not null && !await administration.IsActiveAdminAsync(http.User.ToCurrentUser().Id, http.RequestAborted))
        {
            context.Result = new HttpResultAction(TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden));
            return;
        }

        await next();
    }
}
