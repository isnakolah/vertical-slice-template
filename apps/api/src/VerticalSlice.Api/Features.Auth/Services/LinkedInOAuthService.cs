using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>LinkedIn sign-in over LinkedIn's OAuth 2.0 API. Failures come back as errors from <see cref="OAuthHttpAdapter"/>.</summary>
/// <param name="httpClientFactory">The factory that creates the HTTP client.</param>
/// <param name="configuration">The configuration that holds the credentials.</param>
/// <param name="logger">The logger.</param>
public sealed class LinkedInOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<LinkedInOAuthService> logger
    ) : IOAuthProviderService
{
    private const string TokenUrl = "https://www.linkedin.com/oauth/v2/accessToken";
    private const string ProfileUrl = "https://api.linkedin.com/v2/people/~:(id,firstName,lastName,profilePicture(displayImage~:playableStreams))";
    private const string EmailUrl = "https://api.linkedin.com/v2/emailAddress?q=members&projection=(elements*(handle~))";
    private const string Locale = "en_US";

    private readonly HttpClient _httpClient = httpClientFactory.CreateClient($"{OAuthProvider.LinkedIn}OAuth");

    /// <inheritdoc/>
    public OAuthProvider Provider => OAuthProvider.LinkedIn;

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

        return await _httpClient.RequestTokensAsync(
            request: request,
            provider: Provider,
            logger: logger,
            refreshTokenIfNoneIssued: null,
            cancellationToken: cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Reads the profile, then the email in a second call. The email is optional: when that call fails the profile is
    /// returned without one, and the sign-in answers that the profile is incomplete.
    /// </remarks>
    public async Task<Outcome<OAuthUserInfo, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> GetProfileAsync(
        string accessToken, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, ProfileUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        (LinkedInUserProfile profile, OAuthProviderErrors? error) = await _httpClient.SendToProviderAsync<LinkedInUserProfile>(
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
            return OAuthHttpAdapter.Malformed(Provider, logger, "LinkedIn's profile has no id.");

        using HttpRequestMessage emailRequest = new HttpRequestMessage(HttpMethod.Get, EmailUrl);
        emailRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // The adapter has logged why, when it failed; the email is optional, so the profile goes on without it.
        string? email = (await _httpClient.SendToProviderAsync<LinkedInEmailResponse>(
                request: emailRequest,
                provider: Provider,
                logger: logger,
                cancellationToken: cancellationToken))
            .TryGetValue(out LinkedInEmailResponse? emails, out OAuthProviderErrors? _)
            && emails.Elements is [{ Handle.EmailAddress: string address }, ..]
            ? address
            : null;

        string? firstName = profile.FirstName?.Localized?.GetValueOrDefault(Locale);
        string? lastName = profile.LastName?.Localized?.GetValueOrDefault(Locale);

        return new OAuthUserInfo(
            ProviderUserId: profile.Id,
            Email: email,
            Name: $"{firstName} {lastName}".Trim(),
            FirstName: firstName,
            LastName: lastName);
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

        return await _httpClient.RequestTokensAsync(
            request: request,
            provider: Provider,
            logger: logger,
            refreshTokenIfNoneIssued: refreshToken,
            cancellationToken: cancellationToken);
    }

    // LinkedIn's v2 API names fields in camelCase.
    private sealed record LinkedInUserProfile(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("firstName")] LinkedInLocalizedString? FirstName,
        [property: JsonPropertyName("lastName")] LinkedInLocalizedString? LastName);

    private sealed record LinkedInLocalizedString(
        [property: JsonPropertyName("localized")] Dictionary<string, string>? Localized);

    private sealed record LinkedInEmailResponse(
        [property: JsonPropertyName("elements")] LinkedInEmailElement[]? Elements);

    private sealed record LinkedInEmailElement(
        [property: JsonPropertyName("handle~")] LinkedInEmailHandle? Handle);

    private sealed record LinkedInEmailHandle(
        [property: JsonPropertyName("emailAddress")] string? EmailAddress);
}
