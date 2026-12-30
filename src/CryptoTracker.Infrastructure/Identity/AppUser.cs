using CryptoTracker.Application.Identity;
using Microsoft.AspNetCore.Identity;

namespace CryptoTracker.Infrastructure.Identity;

/// <summary>
/// A person who can sign in. Everyone who can sign in works with the same data;
/// <see cref="IsAdmin"/> additionally allows managing users and the backup.
/// A user is deactivated by locking the account permanently (lockout end far in the future).
/// </summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public const int DisplayNameMaxLength = UserRules.DisplayNameMaxLength;

    // Accounts locked further ahead than this were deactivated on purpose, not by failed attempts.
    private static readonly TimeSpan DeactivatedThreshold = TimeSpan.FromDays(365);

    public string DisplayName { get; set; } = string.Empty;

    public bool IsAdmin { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? LastSignInAt { get; set; }

    /// <summary>
    /// A second address of the same person. The link for setting a password can be sent there
    /// when the first mailbox is out of reach. It is not a name to sign in with.
    /// </summary>
    public string? SecondEmail { get; set; }

    public bool IsDeactivatedAt(DateTimeOffset now) =>
        LockoutEnd is { } end && end > now.Add(DeactivatedThreshold);
}
