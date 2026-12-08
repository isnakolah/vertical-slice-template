using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>A token as the email carries it: the raw, URL-safe value, which is never stored.</summary>
public sealed record IssuedEmailToken(string Token, DateTime ExpiresAt);

/// <summary>
/// Issues and redeems the single-use tokens sent in account emails. Neither method saves: the caller saves once, so
/// a token and what it proves change together.
/// </summary>
public interface IEmailTokenService
{
    /// <summary>
    /// Adds a new token for the purpose to the context, storing only its hash, and sets aside the user's earlier open
    /// ones for it, so only the newest link works.
    /// </summary>
    Task<IssuedEmailToken> IssueAsync(ApplicationUser user, EmailTokenPurpose purpose, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the open token for the purpose, marks it used together with the user's other open ones for that purpose,
    /// and returns its user. <paramref name="onInvalid"/>'s error when it's unknown, expired, used or for another purpose,
    /// or its user is deleted.
    /// </summary>
    Task<Outcome<ApplicationUser, TError>> RedeemAsync<TError>(
        string token, EmailTokenPurpose purpose, Func<TError> onInvalid, CancellationToken cancellationToken)
        where TError : Error;
}
