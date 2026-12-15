namespace VerticalSlice.Api.Features.Auth.Services.Models;

/// <summary>An authorization code, with what's needed to exchange it for a provider's tokens.</summary>
public sealed record OAuthCodeDTO
{
    /// <summary>Gets the authorization code the provider issued after the user's consent.</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>Gets the redirect URI used in the authorization request, which must be registered with the provider.</summary>
    public string RedirectUri { get; init; } = string.Empty;

    /// <summary>Gets the state sent with the authorization request, which prevents CSRF attacks.</summary>
    public string? State { get; init; }

    /// <summary>Gets the PKCE code verifier, for providers that use one.</summary>
    public string? CodeVerifier { get; init; }

    /// <summary>Gets the scopes that were requested.</summary>
    public string? Scope { get; init; }
}
