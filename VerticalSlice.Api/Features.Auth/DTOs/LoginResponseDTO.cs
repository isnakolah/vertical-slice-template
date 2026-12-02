using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Features.Auth.DTOs;

/// <summary>A signed-in session: what login and refresh return. The first four members are OAuth 2.0's (RFC 6749 §5.1), in camelCase.</summary>
public sealed record LoginResponseDTO
{
    public string AccessToken { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;

    /// <summary>How to send the access token: <c>Authorization: Bearer {accessToken}</c>.</summary>
    public string TokenType { get; init; } = "Bearer";

    /// <summary>Seconds until the access token expires, counted from this response, so the client's clock doesn't matter.</summary>
    public int ExpiresIn { get; init; }

    public DateTime AuthTokenExpiry { get; init; }
    public DateTime RefreshTokenExpiry { get; init; }
    public UserViewModel User { get; init; } = null!;

    public static LoginResponseDTO For(ApplicationUser user, IssuedAccessToken accessToken, IssuedRefreshToken refreshToken) => new()
    {
        AccessToken = accessToken.Token,
        ExpiresIn = (int)accessToken.Lifetime.TotalSeconds,
        AuthTokenExpiry = accessToken.ExpiresAt,
        RefreshToken = refreshToken.Token,
        RefreshTokenExpiry = refreshToken.ExpiresAt,
        User = user.ToUserViewModel(),
    };
}
