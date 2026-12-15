using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services.Models;

/// <summary>The app's client ID and secret at a provider, read from <c>OAuth:{Provider}:ClientId</c> and <c>ClientSecret</c>.</summary>
/// <param name="ClientId">The client ID.</param>
/// <param name="ClientSecret">The client secret.</param>
public sealed record OAuthClientCredentials(string ClientId, string ClientSecret)
{
    /// <summary>Reads a provider's credentials, or returns null if either is missing.</summary>
    /// <param name="configuration">The configuration to read from.</param>
    /// <param name="provider">The provider.</param>
    public static OAuthClientCredentials? From(IConfiguration configuration, OAuthProvider provider)
    {
        string? clientId = configuration[$"OAuth:{provider}:ClientId"];
        string? clientSecret = configuration[$"OAuth:{provider}:ClientSecret"];

        return string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret)
            ? null
            : new OAuthClientCredentials(clientId, clientSecret);
    }
}
