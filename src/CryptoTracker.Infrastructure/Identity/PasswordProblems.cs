using CryptoTracker.Application.Identity;
using Microsoft.AspNetCore.Identity;

namespace CryptoTracker.Infrastructure.Identity;

internal static class PasswordProblems
{
    /// <summary>One problem per error Identity reported, in its order; the Api words them.</summary>
    public static IReadOnlyList<PasswordProblem> From(IdentityResult result) =>
        [.. result.Errors.Select(error => error.Code switch
        {
            nameof(IdentityErrorDescriber.PasswordTooShort) => PasswordProblem.TooShort,
            nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) => PasswordProblem.TooFewDifferentCharacters,
            _ => PasswordProblem.Other,
        })];
}
