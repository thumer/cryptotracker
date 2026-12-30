namespace CryptoTracker.Api.Auth;

/// <summary>
/// Marks a controller that needs accounts: signing in, the own account, managing users. The modes
/// without accounts sign everyone in automatically and have none of them (<see cref="SignInSteps.RemoveSignInSteps"/>).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class SignInStepAttribute : Attribute;
