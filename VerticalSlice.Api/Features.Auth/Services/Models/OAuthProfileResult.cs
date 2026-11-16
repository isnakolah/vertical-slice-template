namespace VerticalSlice.Api.Features.Auth.Services.Models;

/// <summary>
/// Result DTO for OAuth profile retrieval operations.
/// Contains success/error information and user profile data to enable consistent
/// happy-path and error-path branching like Email login.
/// </summary>
public sealed record OAuthProfileResult
{
    /// <summary>
    /// Indicates whether the profile retrieval was successful.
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

    /// <summary>
    /// The user's unique identifier from the provider. Only populated on successful retrieval.
    /// </summary>
    public string? ProviderUserId { get; init; }

    /// <summary>
    /// The user's email address from the provider. Only populated on successful retrieval.
    /// </summary>
    public string? Email { get; init; }

    /// <summary>
    /// The user's full name from the provider. Only populated on successful retrieval.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// The user's first name from the provider. Only populated on successful retrieval.
    /// </summary>
    public string? FirstName { get; init; }

    /// <summary>
    /// The user's last name from the provider. Only populated on successful retrieval.
    /// </summary>
    public string? LastName { get; init; }

    /// <summary>
    /// The user's profile picture URL from the provider. Only populated on successful retrieval.
    /// </summary>
    public string? PictureUrl { get; init; }

    /// <summary>
    /// The user's locale/language preference from the provider. Only populated on successful retrieval.
    /// </summary>
    public string? Locale { get; init; }

    /// <summary>
    /// Whether the user's email is verified by the provider. Only populated on successful retrieval.
    /// </summary>
    public bool? EmailVerified { get; init; }

    /// <summary>
    /// Creates a successful profile result.
    /// </summary>
    public static OAuthProfileResult CreateSuccess(
        string providerUserId,
        string? email = null,
        string? name = null,
        string? firstName = null,
        string? lastName = null,
        string? pictureUrl = null,
        string? locale = null,
        bool? emailVerified = null,
        string? providerRefreshToken = null)
    {
        return new OAuthProfileResult
        {
            Success = true,
            ProviderUserId = providerUserId,
            Email = email,
            Name = name,
            FirstName = firstName,
            LastName = lastName,
            PictureUrl = pictureUrl,
            Locale = locale,
            EmailVerified = emailVerified,
            ProviderRefreshToken = providerRefreshToken
        };
    }

    /// <summary>
    /// Creates a failed profile result.
    /// </summary>
    public static OAuthProfileResult CreateFailure(string error, string? providerRefreshToken = null)
    {
        return new OAuthProfileResult
        {
            Success = false,
            Error = error,
            ProviderRefreshToken = providerRefreshToken
        };
    }
}
