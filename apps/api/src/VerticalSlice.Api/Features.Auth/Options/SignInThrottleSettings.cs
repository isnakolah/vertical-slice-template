namespace VerticalSlice.Api;

/// <summary>
/// How failed email-and-password sign-ins lock an email: after <see cref="MaxFailures"/> in a row, for
/// <see cref="FirstLockout"/>, doubling with each failure after a lockout ends, up to <see cref="MaxLockout"/>.
/// </summary>
[Options(nameof(SignInThrottleSettings))]
public sealed class SignInThrottleSettings
{
    /// <summary>Failures in a row that the next attempt is locked after.</summary>
    public int MaxFailures { get; init; } = 5;

    public TimeSpan FirstLockout { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan MaxLockout { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>How long an email's failures are remembered after its last one, when no sign-in succeeds.</summary>
    public TimeSpan ForgetAfter { get; init; } = TimeSpan.FromDays(1);
}
