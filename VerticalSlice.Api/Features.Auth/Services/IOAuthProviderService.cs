using VerticalSlice.Api.Features.Auth.Services.Models;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// Service contract for OAuth authentication operations.
/// Provides methods to handle OAuth code exchange, profile retrieval, and token refresh
/// for external authentication providers.
/// </summary>
public interface IOAuthProviderService
{
    /// <summary>
    /// Exchanges an OAuth authorization code for access and refresh tokens from the specified provider.
    /// </summary>
    /// <param name="provider">The OAuth provider (Google, Facebook, etc.)</param>
    /// <param name="codeDto">The authorization code and related parameters from the OAuth flow</param>
    /// <returns>A task containing the token exchange result with success/error information and provider tokens</returns>
    Task<OAuthTokenResult> ExchangeCodeAsync(OAuthCodeDTO codeDto);

    /// <summary>
    /// Retrieves user profile information from the specified provider using an access token.
    /// </summary>
    /// <param name="provider">The OAuth provider (Google, Facebook, etc.)</param>
    /// <param name="accessToken">The access token obtained from the provider</param>
    /// <returns>A task containing the profile result with success/error information and user data</returns>
    Task<OAuthProfileResult> GetProfileAsync(string accessToken);

    /// <summary>
    /// Refreshes an access token using the provider's refresh token.
    /// </summary>
    /// <param name="provider">The OAuth provider (Google, Facebook, etc.)</param>
    /// <param name="refreshToken">The refresh token obtained from the provider</param>
    /// <returns>A task containing the refresh result with success/error information and new tokens</returns>
    Task<OAuthTokenResult> RefreshProviderTokenAsync(string refreshToken);
}
