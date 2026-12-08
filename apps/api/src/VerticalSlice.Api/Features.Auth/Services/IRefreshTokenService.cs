using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>A refresh token as the client receives it: the raw value, which is never stored.</summary>
public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);

/// <summary>A redeemed refresh token: whose it was, and the one that replaces it.</summary>
public sealed record RotatedRefreshToken(ApplicationUser User, IssuedRefreshToken Replacement);

/// <summary>
/// Issues and rotates refresh tokens. Neither method saves: the caller saves once, with
/// <c>SaveChangesOrErrorAsync</c>, so a sign-in stores its whole session or none of it.
/// </summary>
public interface IRefreshTokenService
{
    /// <summary>Adds a new refresh token for the user to the context, storing only its hash, and returns the raw token.</summary>
    IssuedRefreshToken IssueRefreshToken(ApplicationUser user);

    /// <summary>
    /// Finds whose refresh token this is, revokes it and issues its replacement. The user comes with their roles.
    /// <see cref="AuthErrors.RefreshTokenInvalid"/> when the token isn't one this server issued, is expired or revoked
    /// by signing out, or its user is deleted or inactive. <see cref="AuthErrors.RefreshTokenReused"/> when it was
    /// already rotated: every token issued from it since is revoked, for the caller to save.
    /// </summary>
    Task<Outcome<RotatedRefreshToken, AuthErrors.RefreshTokenInvalid, AuthErrors.RefreshTokenReused>> RotateRefreshTokenAsync(
        string token, CancellationToken cancellationToken);
}
