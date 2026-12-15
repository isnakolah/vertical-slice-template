using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api;

/// <summary>An access token as the client receives it.</summary>
/// <param name="Token">The signed JWT.</param>
/// <param name="Lifetime">How long the token is valid for.</param>
/// <param name="ExpiresAt">When the token expires, in UTC.</param>
public sealed record IssuedAccessToken(string Token, TimeSpan Lifetime, DateTime ExpiresAt);

/// <summary>Issues access tokens.</summary>
public interface ITokenGeneratorService
{
    /// <summary>Signs an access token with the user's active roles and organization.</summary>
    /// <param name="user">The user to issue it to.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<Outcome<IssuedAccessToken, AuthErrors.TokenSigningFailed>> GenerateUserTokenAsync(
        ApplicationUser user, CancellationToken cancellationToken);

    /// <summary>Signs an access token for a user who signed in with a provider.</summary>
    /// <param name="user">The user to issue it to.</param>
    /// <param name="provider">The provider they signed in with.</param>
    /// <param name="providerAccessToken">The provider's access token. Only its hash goes in the token.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<Outcome<IssuedAccessToken, AuthErrors.TokenSigningFailed>> GenerateUserTokenAsync(
        ApplicationUser user, OAuthProvider provider, string providerAccessToken, CancellationToken cancellationToken);
}
