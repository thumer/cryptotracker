namespace CryptoTracker.Api.Auth;

internal static class AuthPolicies
{
    /// <summary>Any signed-in session, even one that has not presented a second factor yet.</summary>
    public const string AnySession = "AnySession";

    /// <summary>A complete session of an administrator: manages users and the backup.</summary>
    public const string Admin = "Admin";

    /// <summary>The device that fetches backups, recognised by its token. Opens the backup endpoints only.</summary>
    public const string Backup = "Backup";
}
