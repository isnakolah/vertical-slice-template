using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>A refresh token as the client receives it: the raw value, which is never stored.</summary>
public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);

public interface IRefreshTokenService
{
    /// <summary>
    /// Generates and persists a new refresh token for the specified user, returning the raw token string.
    /// </summary>
    /// <param name="userId">The identifier of the user.</param>
    /// <param name="cancellationToken"></param>
    /// <returns>The generated refresh token.</returns>
    Task<IssuedRefreshToken> GenerateRefreshTokenAsync(int userId, CancellationToken cancellationToken);

    /// <summary>
    /// Validates the provided refresh token for the user, rotates it (revoking the old token), and returns a new token.
    /// Throws an exception if invalid, expired, or revoked.
    /// </summary>
    /// <param name="token">The existing refresh token.</param>
    /// <param name="userId">The identifier of the user.</param>
    /// <param name="cancellationToken"></param>
    /// <returns>The new refresh token.</returns>
    Task<IssuedRefreshToken> RotateRefreshTokenAsync(string token, int userId, CancellationToken cancellationToken);

    /// <summary>
    /// Revokes the specified refresh token for the user (e.g., on logout).
    /// </summary>
    /// <param name="token">The refresh token to revoke.</param>
    /// <param name="userId">The identifier of the user.</param>
    /// <param name="cancellationToken"></param>
    Task RevokeRefreshTokenAsync(string token, int userId, CancellationToken cancellationToken);
}