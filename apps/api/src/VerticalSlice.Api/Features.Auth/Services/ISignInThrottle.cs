using VerticalSlice.Api.Features.Auth;

namespace VerticalSlice.Api;

/// <summary>Locks sign-in with an email after too many failures in a row.</summary>
/// <remarks>
/// Failures are counted across every client and server, within the limits in <see cref="SignInThrottleSettings"/>. An email
/// with no account is counted the same way, so a lockout says nothing about which accounts exist.
/// </remarks>
public interface ISignInThrottle
{
    /// <summary>Returns the lockout in force for an email, or null if it may try to sign in.</summary>
    /// <param name="normalizedEmail">The normalized email.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<AuthErrors.TooManyAttempts?> CheckAsync(string normalizedEmail, CancellationToken cancellationToken);

    /// <summary>Counts a failed sign-in, and locks the email if it's one too many.</summary>
    /// <param name="normalizedEmail">The normalized email.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task RecordFailureAsync(string normalizedEmail, CancellationToken cancellationToken);

    /// <summary>Clears an email's failures and any lockout, after a successful sign-in or a password reset.</summary>
    /// <param name="normalizedEmail">The normalized email.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken);
}
