namespace VerticalSlice.Api.Features.Auth.Services.Models;

/// <summary>
/// Data transfer object containing OAuth authorization code and related parameters
/// required for token exchange with external providers.
/// </summary>
public sealed record OAuthCodeDTO
{
    /// <summary>
    /// The authorization code received from the OAuth provider after user consent.
    /// </summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>
    /// The redirect URI that was registered with the OAuth provider and used in the authorization request.
    /// </summary>
    public string RedirectUri { get; init; } = string.Empty;

    /// <summary>
    /// Optional state parameter used to prevent CSRF attacks and maintain application state.
    /// </summary>
    public string? State { get; init; }

    /// <summary>
    /// Optional code verifier for PKCE (Proof Key for Code Exchange) flow used by some providers.
    /// </summary>
    public string? CodeVerifier { get; init; }

    /// <summary>
    /// Optional scope parameter specifying the requested permissions/access levels.
    /// </summary>
    public string? Scope { get; init; }
}
