namespace VerticalSlice.Api.Features.Auth.Services.Models;

/// <summary>
/// Result DTO for OAuth token exchange operations.
/// Contains success/error information and provider tokens to enable consistent
/// happy-path and error-path branching like Email login.
/// </summary>
public sealed record OAuthTokenResult
{
    /// <summary>
    /// Indicates whether the token exchange was successful.
    /// </summary>
    public bool Success { get; init; }

    /// <summary>
    /// Error message if the operation failed. Null or empty if successful.
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// The provider's refresh token that can be stored and used for future token refreshes.
    /// Enables the caller to store provider tokens for subsequent operations.
    /// </summary>
    public string? ProviderRefreshToken { get; init; }
    
    
    public DateTime? ProviderRefreshTokenExpiry { get; init; }

    /// <summary>
    /// The access token received from the provider. Only populated on successful exchange.
    /// </summary>
    public string? ProviderAccessToken { get; init; }

    /// <summary>
    /// The expiration time of the access token. Only populated on successful exchange.
    /// </summary>
    public DateTime? ProviderAccessTokenExpiry { get; init; }

    /// <summary>
    /// The scopes granted by the provider. Only populated on successful exchange.
    /// </summary>
    public string? Scope { get; init; }

    /// <summary>
    /// The type of token (usually "Bearer"). Only populated on successful exchange.
    /// </summary>
    public string? TokenType { get; init; }

    /// <summary>
    /// Creates a successful token result.
    /// </summary>
    public static OAuthTokenResult CreateSuccess(
        string accessToken,
        string? providerRefreshToken = null,
        DateTime? accessTokenExpiry = null,
        string? scope = null,
        string tokenType = "Bearer")
    {
        return new OAuthTokenResult
        {
            Success = true,
            ProviderAccessToken = accessToken,
            ProviderRefreshToken = providerRefreshToken,
            ProviderAccessTokenExpiry = accessTokenExpiry,
            Scope = scope,
            TokenType = tokenType
        };
    }

    /// <summary>
    /// Creates a failed token result.
    /// </summary>
    public static OAuthTokenResult CreateFailure(string error)
    {
        return new OAuthTokenResult
        {
            Success = false,
            Error = error
        };
    }
}
