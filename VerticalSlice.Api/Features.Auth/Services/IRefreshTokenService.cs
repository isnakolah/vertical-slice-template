using VerticalSlice.Api.Features.Auth;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>A refresh token as the client receives it: the raw value, which is never stored.</summary>
public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);

/// <summary>
/// Issues and rotates refresh tokens. Neither method saves: the caller saves once, with
/// <c>SaveChangesOrErrorAsync</c>, so a sign-in stores its whole session or none of it.
/// </summary>
public interface IRefreshTokenService
{
    /// <summary>Adds a new refresh token for the user to the context, storing only its hash, and returns the raw token.</summary>
    IssuedRefreshToken IssueRefreshToken(ApplicationUser user);

    /// <summary>
    /// Revokes the user's refresh token and issues its replacement. <see cref="AuthErrors.RefreshTokenInvalid"/> when the
    /// token isn't one this user was issued, or is expired, revoked or already rotated.
    /// </summary>
    Task<Outcome<IssuedRefreshToken, AuthErrors.RefreshTokenInvalid>> RotateRefreshTokenAsync(
        string token, ApplicationUser user, CancellationToken cancellationToken);
}
