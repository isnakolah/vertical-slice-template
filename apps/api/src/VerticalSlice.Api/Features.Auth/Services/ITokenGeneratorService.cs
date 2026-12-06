using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api;

/// <summary>An access token (a JWT) as the client receives it.</summary>
public sealed record IssuedAccessToken(string Token, TimeSpan Lifetime, DateTime ExpiresAt);

public interface ITokenGeneratorService
{
    /// <summary>
    /// Signs a JWT for the user, with their active roles and the organization they're an active member of. The caller
    /// has already loaded the user, so a user who doesn't exist isn't a failure here: the caller reports it.
    /// </summary>
    Task<Outcome<IssuedAccessToken, AuthErrors.TokenSigningFailed>> GenerateUserTokenAsync(
        ApplicationUser user, CancellationToken cancellationToken);

    /// <summary>
    /// As <see cref="GenerateUserTokenAsync(ApplicationUser, CancellationToken)"/>, with the provider the user signed
    /// in with and a hash of the provider's access token as claims.
    /// </summary>
    Task<Outcome<IssuedAccessToken, AuthErrors.TokenSigningFailed>> GenerateUserTokenAsync(
        ApplicationUser user, OAuthProvider provider, string providerAccessToken, CancellationToken cancellationToken);
}
