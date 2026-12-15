namespace VerticalSlice.Kernel;

/// <summary>
/// Limits an endpoint per client under the <see cref="PolicyName"/> rate limiting policy. For routes
/// that handle credentials, where repeated calls could guess them or use up the CPU hashing them.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class PasswordRateLimitedAttribute : Attribute
{
    /// <summary>The name of the policy, which the app must register in <c>AddRateLimiter</c>.</summary>
    public const string PolicyName = "password";
}
