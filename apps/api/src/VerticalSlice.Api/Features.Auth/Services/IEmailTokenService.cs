using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>An email token as the email carries it.</summary>
/// <param name="Token">The raw, URL-safe token, which is never stored.</param>
/// <param name="ExpiresAt">When the token expires, in UTC.</param>
public sealed record IssuedEmailToken(string Token, DateTime ExpiresAt);

/// <summary>Issues and redeems the single-use tokens sent in account emails.</summary>
/// <remarks>Neither method saves: the caller saves once, so a token and what it proves change together.</remarks>
public interface IEmailTokenService
{
    /// <summary>Issues a new token, which replaces the user's earlier ones for the same purpose.</summary>
    /// <param name="user">The user to issue it to.</param>
    /// <param name="purpose">What the token is for.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IssuedEmailToken> IssueAsync(ApplicationUser user, EmailTokenPurpose purpose, CancellationToken cancellationToken);

    /// <summary>Marks a token as used and returns its user.</summary>
    /// <param name="token">The raw token from the email.</param>
    /// <param name="purpose">What the token must be for.</param>
    /// <param name="onInvalid">A function to create the error for a token that can't be redeemed.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <remarks>
    /// A token can't be redeemed if it's unknown, expired, used or for another purpose, or if its user is deleted. The user's
    /// other open tokens for the purpose are marked as used too.
    /// </remarks>
    Task<Outcome<ApplicationUser, TError>> RedeemAsync<TError>(
        string token, EmailTokenPurpose purpose, Func<TError> onInvalid, CancellationToken cancellationToken)
        where TError : Error;
}
