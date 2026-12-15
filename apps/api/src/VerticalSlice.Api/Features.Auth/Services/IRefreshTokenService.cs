using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>A refresh token as the client receives it.</summary>
/// <param name="Token">The raw token, which is never stored.</param>
/// <param name="ExpiresAt">When the token expires, in UTC.</param>
public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);

/// <summary>A redeemed refresh token.</summary>
/// <param name="User">The user it belonged to, with their roles.</param>
/// <param name="Replacement">The token that replaces it.</param>
public sealed record RotatedRefreshToken(ApplicationUser User, IssuedRefreshToken Replacement);

/// <summary>Issues and rotates refresh tokens.</summary>
/// <remarks>Neither method saves: the caller saves once, so a sign-in stores its whole session or none of it.</remarks>
public interface IRefreshTokenService
{
    /// <summary>Issues a new refresh token.</summary>
    /// <param name="user">The user to issue it to.</param>
    IssuedRefreshToken IssueRefreshToken(ApplicationUser user);

    /// <summary>Revokes a refresh token and issues its replacement.</summary>
    /// <param name="token">The raw token the client sent.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <remarks>
    /// Returns <see cref="AuthErrors.RefreshTokenInvalid"/> if the token is unknown, expired or revoked, or its user is deleted
    /// or inactive. Returns <see cref="AuthErrors.RefreshTokenReused"/> if it was already rotated: every token issued from it
    /// since is revoked, and the caller must save that too.
    /// </remarks>
    Task<Outcome<RotatedRefreshToken, AuthErrors.RefreshTokenInvalid, AuthErrors.RefreshTokenReused>> RotateRefreshTokenAsync(
        string token, CancellationToken cancellationToken);
}
