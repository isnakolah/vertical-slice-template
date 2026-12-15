using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>Facebook sign-in over the Graph API. Failures come back as errors from <see cref="OAuthHttpAdapter"/>.</summary>
/// <param name="httpClientFactory">The factory that creates the HTTP client.</param>
/// <param name="configuration">The configuration that holds the credentials.</param>
/// <param name="logger">The logger.</param>
public sealed class FacebookOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<FacebookOAuthService> logger
    ) : IOAuthProviderService
{
    private const string TokenUrl = "https://graph.facebook.com/v18.0/oauth/access_token";
    private const string RefreshUrl = "https://graph.facebook.com/oauth/access_token";
    private const string ProfileUrl = "https://graph.facebook.com/me?fields=id,name,email,first_name,last_name,picture";

    private readonly HttpClient _httpClient = httpClientFactory.CreateClient($"{OAuthProvider.Facebook}OAuth");

    /// <inheritdoc/>
    public OAuthProvider Provider => OAuthProvider.Facebook;

    /// <inheritdoc/>
    public async Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> ExchangeCodeAsync(
        OAuthCodeDTO code, CancellationToken cancellationToken)
    {
        OAuthClientCredentials? credentials = OAuthClientCredentials.From(configuration, Provider);

        if (credentials is null)
            return OAuthHttpAdapter.NotConfigured(Provider, logger);

        string url = TokenUrl
                     + $"?client_id={Uri.EscapeDataString(credentials.ClientId)}"
                     + $"&redirect_uri={Uri.EscapeDataString(code.RedirectUri)}"
                     + $"&client_secret={Uri.EscapeDataString(credentials.ClientSecret)}"
                     + $"&code={Uri.EscapeDataString(code.Code)}";

        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url);

        // Facebook issues no refresh token by default.
        return await _httpClient.RequestTokensAsync(
            request: request,
            provider: Provider,
            logger: logger,
            refreshTokenIfNoneIssued: null,
            cancellationToken: cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Outcome<OAuthUserInfo, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> GetProfileAsync(
        string accessToken, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{ProfileUrl}&access_token={Uri.EscapeDataString(accessToken)}");

        (FacebookUserProfile profile, OAuthProviderErrors? error) = await _httpClient.SendToProviderAsync<FacebookUserProfile>(
            request: request,
            provider: Provider,
            logger: logger,
            cancellationToken: cancellationToken);

        if (error != null)
            return error switch
            {
                AuthErrors.ProviderRejected rejected => rejected,
                AuthErrors.ProviderUnavailable unavailable => unavailable,
            };

        if (string.IsNullOrEmpty(profile.Id))
            return OAuthHttpAdapter.Malformed(Provider, logger, "Facebook's profile has no id.");

        return new OAuthUserInfo(
            ProviderUserId: profile.Id,
            Email: profile.Email,
            Name: profile.Name,
            FirstName: profile.FirstName,
            LastName: profile.LastName,
            PictureUrl: profile.Picture?.Data?.Url);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Facebook has no refresh tokens: a long-lived access token is exchanged for a new one (fb_exchange_token), and
    /// the new access token stands in as the refresh token for next time.
    /// </remarks>
    public async Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> RefreshAsync(
        string refreshToken, CancellationToken cancellationToken)
    {
        OAuthClientCredentials? credentials = OAuthClientCredentials.From(configuration, Provider);

        if (credentials is null)
            return OAuthHttpAdapter.NotConfigured(Provider, logger);

        string url = RefreshUrl
                     + "?grant_type=fb_exchange_token"
                     + $"&client_id={Uri.EscapeDataString(credentials.ClientId)}"
                     + $"&client_secret={Uri.EscapeDataString(credentials.ClientSecret)}"
                     + $"&fb_exchange_token={Uri.EscapeDataString(refreshToken)}";

        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url);

        (OAuthTokens tokens, OAuthProviderErrors? error) = await _httpClient.RequestTokensAsync(
            request: request,
            provider: Provider,
            logger: logger,
            refreshTokenIfNoneIssued: null,
            cancellationToken: cancellationToken);

        if (error != null)
            return error switch
            {
                AuthErrors.ProviderRejected rejected => rejected,
                AuthErrors.ProviderUnavailable unavailable => unavailable,
            };

        return tokens with { RefreshToken = tokens.AccessToken };
    }

    private sealed record FacebookUserProfile(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("email")] string? Email,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("first_name")] string? FirstName,
        [property: JsonPropertyName("last_name")] string? LastName,
        [property: JsonPropertyName("picture")] FacebookPicture? Picture);

    private sealed record FacebookPicture(
        [property: JsonPropertyName("data")] FacebookPictureData? Data);

    private sealed record FacebookPictureData(
        [property: JsonPropertyName("url")] string? Url);
}
