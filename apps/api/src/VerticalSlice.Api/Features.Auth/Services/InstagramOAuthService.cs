using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// Instagram sign-in over its OAuth API. Instagram never shares an email, so a sign-in with it answers that the profile
/// is incomplete. Failures come back as errors from <see cref="OAuthHttpAdapter"/>.
/// </summary>
/// <param name="httpClientFactory">The factory that creates the HTTP client.</param>
/// <param name="configuration">The configuration that holds the credentials.</param>
/// <param name="logger">The logger.</param>
public sealed class InstagramOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<InstagramOAuthService> logger
    ) : IOAuthProviderService
{
    private const string TokenUrl = "https://api.instagram.com/oauth/access_token";
    private const string ProfileUrl = "https://graph.instagram.com/me?fields=id,username,account_type";

    private readonly HttpClient _httpClient = httpClientFactory.CreateClient($"{OAuthProvider.Instagram}OAuth");

    /// <inheritdoc/>
    public OAuthProvider Provider => OAuthProvider.Instagram;

    /// <inheritdoc/>
    public async Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> ExchangeCodeAsync(
        OAuthCodeDTO code, CancellationToken cancellationToken)
    {
        OAuthClientCredentials? credentials = OAuthClientCredentials.From(configuration, Provider);

        if (credentials is null)
            return OAuthHttpAdapter.NotConfigured(Provider, logger);

        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code.Code,
            ["redirect_uri"] = code.RedirectUri,
            ["client_id"] = credentials.ClientId,
            ["client_secret"] = credentials.ClientSecret
        });

        // Instagram issues no refresh token.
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

        (InstagramUserProfile profile, OAuthProviderErrors? error) = await _httpClient.SendToProviderAsync<InstagramUserProfile>(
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
            return OAuthHttpAdapter.Malformed(Provider, logger, "Instagram's profile has no id.");

        return new OAuthUserInfo(
            ProviderUserId: profile.Id,
            Name: profile.Username);
    }

    /// <inheritdoc/>
    /// <remarks>Not supported here: the client signs in with Instagram again.</remarks>
    public Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> RefreshAsync(
        string refreshToken, CancellationToken cancellationToken)
    {
        logger.LogWarning("{Provider} tokens can't be refreshed", Provider);

        return Task.FromResult<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>>(
            new AuthErrors.ProviderRejected(Provider));
    }

    private sealed record InstagramUserProfile(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("username")] string? Username);
}
