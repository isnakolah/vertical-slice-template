using System.Text.Json;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// Instagram OAuth service implementation for handling authentication with Instagram.
/// </summary>
public sealed class InstagramOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<InstagramOAuthService> logger,
        IApplicationDbContext context
    ) : IOAuthProviderService
{
    private readonly HttpClient _httpClient = httpClientFactory.CreateClient(nameof(Provider));

    private static OAuthProvider Provider => OAuthProvider.Instagram;

    public async Task<OAuthTokenResult> ExchangeCodeAsync(OAuthCodeDTO codeDto)
    {
        try
        {
            var clientId = configuration["OAuth:Instagram:ClientId"];
            var clientSecret = configuration["OAuth:Instagram:ClientSecret"];

            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                logger.LogError("Instagram OAuth configuration is missing");
                return OAuthTokenResult.CreateFailure("OAuth configuration is missing");
            }

            var tokenRequestParams = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = codeDto.Code,
                ["redirect_uri"] = codeDto.RedirectUri,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret
            };

            var tokenContent = new FormUrlEncodedContent(tokenRequestParams);
            var tokenResponse = await _httpClient.PostAsync("https://api.instagram.com/oauth/access_token", tokenContent);

            if (!tokenResponse.IsSuccessStatusCode)
            {
                var errorContent = await tokenResponse.Content.ReadAsStringAsync();
                logger.LogWarning("Instagram token exchange failed: {StatusCode} - {Error}", tokenResponse.StatusCode, errorContent);
                return OAuthTokenResult.CreateFailure($"Token exchange failed: {tokenResponse.StatusCode}");
            }

            var tokenResponseContent = await tokenResponse.Content.ReadAsStringAsync();
            var tokenData = JsonSerializer.Deserialize<InstagramTokenResponse>(tokenResponseContent);

            if (tokenData?.access_token == null)
            {
                logger.LogWarning("Instagram token response missing access_token");
                return OAuthTokenResult.CreateFailure("Invalid token response");
            }

            return OAuthTokenResult.CreateSuccess(
                accessToken: tokenData.access_token,
                providerRefreshToken: null, // Instagram doesn't provide refresh tokens by default
                accessTokenExpiry: DateTime.UtcNow.AddSeconds(3600),
                scope: null,
                tokenType: "Bearer"
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Instagram token exchange");
            return OAuthTokenResult.CreateFailure("Network error during token exchange");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Instagram token exchange");
            return OAuthTokenResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<OAuthProfileResult> GetProfileAsync(string accessToken)
    {
        try
        {
            var profileUrl = $"https://graph.instagram.com/me?fields=id,username,account_type&access_token={Uri.EscapeDataString(accessToken)}";
            var response = await _httpClient.GetAsync(profileUrl);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                logger.LogWarning("Instagram profile request failed: {StatusCode} - {Error}", response.StatusCode, errorContent);
                return OAuthProfileResult.CreateFailure($"Profile request failed: {response.StatusCode}");
            }

            var profileContent = await response.Content.ReadAsStringAsync();
            var profileData = JsonSerializer.Deserialize<InstagramUserProfile>(profileContent);

            if (profileData?.id == null)
            {
                logger.LogWarning("Instagram profile response missing user id");
                return OAuthProfileResult.CreateFailure("Invalid profile response");
            }

            return OAuthProfileResult.CreateSuccess(
                providerUserId: profileData.id,
                name: profileData.username
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Instagram profile retrieval");

            return OAuthProfileResult.CreateFailure("Network error during profile retrieval");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Instagram profile retrieval");
            return OAuthProfileResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<OAuthTokenResult> RefreshProviderTokenAsync(string refreshToken)
    {
        logger.LogWarning("Instagram doesn't support token refresh");

        return OAuthTokenResult.CreateFailure("Instagram doesn't support token refresh");
    }

    public async Task<ApplicationUserOAuthRefreshToken?> UpdateOrCreateTokenAsync(ApplicationUserID userId, OAuthTokenResult tokenResult)
    {
        try
        {
            var existingToken = await context
                .GetQueryable<ApplicationUserOAuthRefreshToken>()
                .FirstOrDefaultAsync(t => t.UserId == userId && t.Provider == Provider && !t.IsDeleted);

            var currentUser = await context.GetQueryable<ApplicationUser>()
                .FirstAsync(user => user.ID == userId && !user.IsActive);

            if (existingToken is not null)
            {
                var updatedToken = ApplicationUserOAuthRefreshToken.Create(
                    user: currentUser,
                    provider: Provider,
                    refreshTokenHash: tokenResult.ProviderRefreshToken ?? string.Empty,
                    expiresAt: tokenResult.ProviderRefreshTokenExpiry ?? DateTime.UtcNow.AddHours(1),
                    scope: tokenResult.Scope
                );

                existingToken.Replace(updatedToken);

                context.Update(existingToken);

                await context.SaveChangesAsync();

                return updatedToken;
            }

            var newToken = ApplicationUserOAuthRefreshToken.Create(
                user: currentUser,
                provider: OAuthProvider.Instagram,
                refreshTokenHash: tokenResult.ProviderRefreshToken ?? string.Empty,
                expiresAt: tokenResult.ProviderRefreshTokenExpiry ?? DateTime.UtcNow.AddHours(1),
                scope: tokenResult.Scope
            );

            context.Add(newToken);

            await context.SaveChangesAsync();

            return newToken;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error updating/creating Instagram OAuth token for user {UserId}", userId);
            return null;
        }
    }

    // Internal DTOs for Instagram API responses
    private record InstagramTokenResponse(
        string? access_token
    );

    private record InstagramUserProfile(
        string? id,
        string? username
    );
}
