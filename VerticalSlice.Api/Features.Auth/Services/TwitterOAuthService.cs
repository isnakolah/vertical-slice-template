using System.Text.Json;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// Twitter OAuth service implementation for handling authentication with Twitter.
/// </summary>
public sealed class TwitterOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<TwitterOAuthService> logger,
        IApplicationDbContext context
    ) : IOAuthProviderService
{
    private readonly HttpClient _httpClient = httpClientFactory.CreateClient(nameof(Provider));

    public OAuthProvider Provider => OAuthProvider.Twitter;

    public async Task<OAuthTokenResult> ExchangeCodeAsync(OAuthCodeDTO codeDto)
    {
        try
        {
            var clientId = configuration["OAuth:Twitter:ClientId"];
            var clientSecret = configuration["OAuth:Twitter:ClientSecret"];

            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                logger.LogError("Twitter OAuth configuration is missing");
                return OAuthTokenResult.CreateFailure("OAuth configuration is missing");
            }

            var tokenRequestParams = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = codeDto.Code,
                ["redirect_uri"] = codeDto.RedirectUri,
                ["client_id"] = clientId,
                ["code_verifier"] = codeDto.CodeVerifier ?? string.Empty
            };

            var authHeader = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{clientId}:{clientSecret}"));
            _httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", authHeader);

            var tokenContent = new FormUrlEncodedContent(tokenRequestParams);
            var tokenResponse = await _httpClient.PostAsync("https://api.twitter.com/2/oauth2/token", tokenContent);

            if (!tokenResponse.IsSuccessStatusCode)
            {
                var errorContent = await tokenResponse.Content.ReadAsStringAsync();
                logger.LogWarning("Twitter token exchange failed: {StatusCode} - {Error}", tokenResponse.StatusCode, errorContent);
                return OAuthTokenResult.CreateFailure($"Token exchange failed: {tokenResponse.StatusCode}");
            }

            var tokenResponseContent = await tokenResponse.Content.ReadAsStringAsync();
            var tokenData = JsonSerializer.Deserialize<TwitterTokenResponse>(tokenResponseContent);

            if (tokenData?.access_token == null)
            {
                logger.LogWarning("Twitter token response missing access_token");
                return OAuthTokenResult.CreateFailure("Invalid token response");
            }

            var expiresIn = tokenData.expires_in ?? 3600;
            var expiry = DateTime.UtcNow.AddSeconds(expiresIn);

            return OAuthTokenResult.CreateSuccess(
                accessToken: tokenData.access_token,
                providerRefreshToken: null, // Twitter doesn't provide refresh tokens
                accessTokenExpiry: expiry,
                scope: tokenData.scope,
                tokenType: tokenData.token_type ?? "Bearer"
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Twitter token exchange");
            return OAuthTokenResult.CreateFailure("Network error during token exchange");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Twitter token exchange");
            return OAuthTokenResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<OAuthProfileResult> GetProfileAsync(string accessToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.twitter.com/2/me");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                logger.LogWarning("Twitter profile request failed: {StatusCode} - {Error}", response.StatusCode, errorContent);
                return OAuthProfileResult.CreateFailure($"Profile request failed: {response.StatusCode}");
            }

            var profileContent = await response.Content.ReadAsStringAsync();
            var profileData = JsonSerializer.Deserialize<TwitterUserProfile>(profileContent);

            if (profileData?.id == null)
            {
                logger.LogWarning("Twitter profile response missing user id");
                return OAuthProfileResult.CreateFailure("Invalid profile response");
            }

            return OAuthProfileResult.CreateSuccess(
                providerUserId: profileData.id,
                name: profileData.name,
                pictureUrl: profileData.profile_image_url,
                locale: null // Twitter doesn't provide locale information
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Twitter profile retrieval");
            return OAuthProfileResult.CreateFailure("Network error during profile retrieval");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Twitter profile retrieval");
            return OAuthProfileResult.CreateFailure("An unexpected error occurred");
        }
    }

    public Task<OAuthTokenResult> RefreshProviderTokenAsync(string refreshToken)
    {
        logger.LogWarning("Twitter doesn't support token refresh");
        
        return Task.FromResult(OAuthTokenResult.CreateFailure("Twitter doesn't support token refresh"));
    }

    public async Task<ApplicationUserOAuthRefreshToken?> UpdateOrCreateTokenAsync(ApplicationUserID userId, OAuthTokenResult tokenResult)
    {
        try
        {
            var existingToken = await context.GetQueryable<ApplicationUserOAuthRefreshToken>()
                .FirstOrDefaultAsync(t => t.UserId == userId && t.Provider == Provider && !t.IsDeleted);

            var currentUser = await context.GetQueryable<ApplicationUser>()
                .FirstAsync(user => user.ID == userId && user.IsActive);

            var refreshTokenHash = tokenResult.ProviderRefreshToken ?? string.Empty;
            var expiresAt = tokenResult.ProviderAccessTokenExpiry ?? DateTime.UtcNow.AddHours(1);

            if (existingToken != null)
            {
                var updatedToken = ApplicationUserOAuthRefreshToken.Create(
                    user: currentUser,
                    provider: OAuthProvider.Twitter,
                    refreshTokenHash: refreshTokenHash,
                    expiresAt: expiresAt,
                    scope: tokenResult.Scope);

                existingToken.Replace(updatedToken);
                context.Update(existingToken);
                await context.SaveChangesAsync();
                return existingToken;
            }

            var newToken = ApplicationUserOAuthRefreshToken.Create(
                user: currentUser,
                provider: OAuthProvider.Twitter,
                refreshTokenHash: refreshTokenHash,
                expiresAt: expiresAt,
                scope: tokenResult.Scope);

            context.Add(newToken);
            await context.SaveChangesAsync();
            return newToken;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error updating/creating Twitter OAuth token for user {UserId}", userId);
            return null;
        }
    }

    // Internal DTOs for Twitter API responses
    private record TwitterTokenResponse(
        string? access_token,
        string? token_type,
        int? expires_in,
        string? scope
    );

    private record TwitterUserProfile(
        string? id,
        string? name,
        string? profile_image_url
    );
}
