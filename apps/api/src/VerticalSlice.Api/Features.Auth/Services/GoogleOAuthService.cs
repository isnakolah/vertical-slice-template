using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>Google sign-in over Google's OAuth 2.0 API. Failures come back as errors from <see cref="OAuthHttpAdapter"/>.</summary>
/// <param name="httpClientFactory">The factory that creates the HTTP client.</param>
/// <param name="configuration">The configuration that holds the credentials.</param>
/// <param name="logger">The logger.</param>
public sealed class GoogleOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<GoogleOAuthService> logger
    ) : IOAuthProviderService
{
    private const string TokenUrl = "https://oauth2.googleapis.com/token";
    private const string ProfileUrl = "https://www.googleapis.com/oauth2/v2/userinfo";

    private readonly HttpClient _httpClient = httpClientFactory.CreateClient($"{OAuthProvider.Google}OAuth");

    /// <inheritdoc/>
    public OAuthProvider Provider => OAuthProvider.Google;

    /// <inheritdoc/>
    public async Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> ExchangeCodeAsync(
        OAuthCodeDTO code, CancellationToken cancellationToken)
    {
        OAuthClientCredentials? credentials = OAuthClientCredentials.From(configuration, Provider);

        if (credentials is null)
            return OAuthHttpAdapter.NotConfigured(Provider, logger);

        Dictionary<string, string> form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code.Code,
            ["redirect_uri"] = code.RedirectUri,
            ["client_id"] = credentials.ClientId,
            ["client_secret"] = credentials.ClientSecret
        };

        if (!string.IsNullOrEmpty(code.CodeVerifier))
            form["code_verifier"] = code.CodeVerifier;

        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
        request.Content = new FormUrlEncodedContent(form);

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
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, ProfileUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        (GoogleUserProfile profile, OAuthProviderErrors? error) = await _httpClient.SendToProviderAsync<GoogleUserProfile>(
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
            return OAuthHttpAdapter.Malformed(Provider, logger, "Google's profile has no id.");

        return new OAuthUserInfo(
            ProviderUserId: profile.Id,
            Email: profile.Email,
            Name: profile.Name,
            FirstName: profile.GivenName,
            LastName: profile.FamilyName,
            PictureUrl: profile.Picture,
            Locale: profile.Locale,
            EmailVerified: profile.VerifiedEmail);
    }

    /// <inheritdoc/>
    public async Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> RefreshAsync(
        string refreshToken, CancellationToken cancellationToken)
    {
        OAuthClientCredentials? credentials = OAuthClientCredentials.From(configuration, Provider);

        if (credentials is null)
            return OAuthHttpAdapter.NotConfigured(Provider, logger);

        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = credentials.ClientId,
            ["client_secret"] = credentials.ClientSecret
        });

        // Google usually keeps the refresh token the same and doesn't send it again.
        return await _httpClient.RequestTokensAsync(
            request: request,
            provider: Provider,
            logger: logger,
            refreshTokenIfNoneIssued: refreshToken,
            cancellationToken: cancellationToken);
    }

    private sealed record GoogleUserProfile(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("email")] string? Email,
        [property: JsonPropertyName("verified_email")] bool? VerifiedEmail,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("given_name")] string? GivenName,
        [property: JsonPropertyName("family_name")] string? FamilyName,
        [property: JsonPropertyName("picture")] string? Picture,
        [property: JsonPropertyName("locale")] string? Locale);
}
