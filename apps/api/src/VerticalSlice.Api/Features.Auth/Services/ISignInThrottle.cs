using VerticalSlice.Api.Features.Auth;

namespace VerticalSlice.Api;

/// <summary>
/// Counts failed email-and-password sign-ins per normalized email, across every client and instance, and locks the
/// email once too many fail in a row (<see cref="SignInThrottleSettings"/>). An email with no account is counted the
/// same way, so a lockout says nothing about which accounts exist.
/// </summary>
public interface ISignInThrottle
{
    /// <summary>The lockout in force for the email, or null when it may try to sign in.</summary>
    Task<AuthErrors.TooManyAttempts?> CheckAsync(string normalizedEmail, CancellationToken cancellationToken);

    /// <summary>Counts a failed sign-in, locking the email when it's one too many.</summary>
    Task RecordFailureAsync(string normalizedEmail, CancellationToken cancellationToken);

    /// <summary>Forgets the email's failures and any lockout: after a successful sign-in or a password reset.</summary>
    Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken);
}
