namespace VerticalSlice.Api;

/// <summary>The cost of new password hashes. Raising it rehashes each account's password at its next sign-in.</summary>
[Options(nameof(PasswordHashingSettings))]
public sealed class PasswordHashingSettings
{
    /// <summary>PBKDF2-HMAC-SHA256 iterations per hash: OWASP's recommendation by default.</summary>
    public int Iterations { get; init; } = 600_000;
}
