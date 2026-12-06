using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services.Models;

/// <summary>The app's client ID and secret at a provider, read from <c>OAuth:{Provider}:ClientId</c> and <c>ClientSecret</c>.</summary>
public sealed record OAuthClientCredentials(string ClientId, string ClientSecret)
{
    /// <summary>The provider's credentials, or null when either is missing: the provider isn't configured.</summary>
    public static OAuthClientCredentials? From(IConfiguration configuration, OAuthProvider provider)
    {
        string? clientId = configuration[$"OAuth:{provider}:ClientId"];
        string? clientSecret = configuration[$"OAuth:{provider}:ClientSecret"];

        return string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret)
            ? null
            : new OAuthClientCredentials(clientId, clientSecret);
    }
}
