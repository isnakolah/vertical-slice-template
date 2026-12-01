namespace VerticalSlice.Api.Features.Auth.Services.Models;

/// <summary>The tokens a provider issued for an authorization code or a refresh token.</summary>
/// <param name="AccessToken">The provider's access token, used to read the profile. Never logged or sent in an error.</param>
/// <param name="RefreshToken">The provider's refresh token, when it issues one.</param>
/// <param name="AccessTokenExpiresAt">When the access token expires, in UTC.</param>
/// <param name="Scope">The scopes the provider granted, when it says.</param>
public sealed record OAuthTokens(
    string AccessToken,
    string? RefreshToken,
    DateTime AccessTokenExpiresAt,
    string? Scope);
