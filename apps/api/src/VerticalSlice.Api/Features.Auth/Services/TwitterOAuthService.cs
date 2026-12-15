using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// Twitter (X) sign-in over its OAuth 2.0 API, with PKCE. Twitter never shares an email, so a sign-in with it answers
/// that the profile is incomplete. Failures come back as errors from <see cref="OAuthHttpAdapter"/>.
/// </summary>
/// <param name="httpClientFactory">The factory that creates the HTTP client.</param>
/// <param name="configuration">The configuration that holds the credentials.</param>
/// <param name="logger">The logger.</param>
public sealed class TwitterOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<TwitterOAuthService> logger
    ) : IOAuthProviderService
{
    private const string TokenUrl = "https://api.twitter.com/2/oauth2/token";
    private const string ProfileUrl = "https://api.twitter.com/2/users/me?user.fields=profile_image_url";

    private readonly HttpClient _httpClient = httpClientFactory.CreateClient($"{OAuthProvider.Twitter}OAuth");

    /// <inheritdoc/>
    public OAuthProvider Provider => OAuthProvider.Twitter;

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
            ["code_verifier"] = code.CodeVerifier ?? string.Empty
        });

        // A confidential client authenticates with Basic auth. Set on the request, not the shared client.
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.ClientId}:{credentials.ClientSecret}")));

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

        (TwitterUserResponse response, OAuthProviderErrors? error) = await _httpClient.SendToProviderAsync<TwitterUserResponse>(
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

        if (response.Data is not { Id: { Length: > 0 } id } user)
            return OAuthHttpAdapter.Malformed(Provider, logger, "Twitter's profile has no id.");

        return new OAuthUserInfo(
            ProviderUserId: id,
            Name: user.Name,
            PictureUrl: user.ProfileImageUrl);
    }

    /// <inheritdoc/>
    /// <remarks>Not supported here: the client signs in with Twitter again.</remarks>
    public Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> RefreshAsync(
        string refreshToken, CancellationToken cancellationToken)
    {
        logger.LogWarning("{Provider} tokens can't be refreshed", Provider);

        return Task.FromResult<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>>(
            new AuthErrors.ProviderRejected(Provider));
    }

    // Twitter's v2 API wraps the user in "data".
    private sealed record TwitterUserResponse(
        [property: JsonPropertyName("data")] TwitterUser? Data);

    private sealed record TwitterUser(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("profile_image_url")] string? ProfileImageUrl);
}
