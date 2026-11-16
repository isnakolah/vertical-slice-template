using System.Text.Json;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// Facebook OAuth service implementation for handling authentication with Facebook.
/// </summary>
public sealed class FacebookOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<FacebookOAuthService> logger,
        IApplicationDbContext context
    ) : IOAuthProviderService
{
    private readonly HttpClient _httpClient = httpClientFactory.CreateClient(nameof(Provider));

    private static OAuthProvider Provider => OAuthProvider.Facebook;

    public async Task<OAuthTokenResult> ExchangeCodeAsync(OAuthCodeDTO codeDto)
    {
        try
        {
            var clientId = configuration["OAuth:Facebook:ClientId"];
            var clientSecret = configuration["OAuth:Facebook:ClientSecret"];

            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                logger.LogError("Facebook OAuth configuration is missing");
                return OAuthTokenResult.CreateFailure("OAuth configuration is missing");
            }

            var tokenUrl = $"https://graph.facebook.com/v18.0/oauth/access_token" +
                          $"?client_id={Uri.EscapeDataString(clientId)}" +
                          $"&redirect_uri={Uri.EscapeDataString(codeDto.RedirectUri)}" +
                          $"&client_secret={Uri.EscapeDataString(clientSecret)}" +
                          $"&code={Uri.EscapeDataString(codeDto.Code)}";

            var tokenResponse = await _httpClient.GetAsync(tokenUrl);

            if (!tokenResponse.IsSuccessStatusCode)
            {
                var errorContent = await tokenResponse.Content.ReadAsStringAsync();

                logger.LogWarning("Facebook token exchange failed: {StatusCode} - {Error}", tokenResponse.StatusCode, errorContent);
                return OAuthTokenResult.CreateFailure($"Token exchange failed: {tokenResponse.StatusCode}");
            }

            var tokenResponseContent = await tokenResponse.Content.ReadAsStringAsync();
            var tokenData = JsonSerializer.Deserialize<FacebookTokenResponse>(tokenResponseContent);

            if (tokenData?.access_token == null)
            {
                logger.LogWarning("Facebook token response missing access_token");
                return OAuthTokenResult.CreateFailure("Invalid token response");
            }

            var expiresIn = tokenData.expires_in ?? 3600;
            var expiry = DateTime.UtcNow.AddSeconds(expiresIn);

            return OAuthTokenResult.CreateSuccess(
                accessToken: tokenData.access_token,
                providerRefreshToken: null, // Facebook doesn't provide refresh tokens by default
                accessTokenExpiry: expiry,
                scope: null,
                tokenType: tokenData.token_type ?? "Bearer"
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Facebook token exchange");

            return OAuthTokenResult.CreateFailure("Network error during token exchange");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Facebook token exchange");

            return OAuthTokenResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<OAuthProfileResult> GetProfileAsync(string accessToken)
    {
        try
        {
            var profileUrl = $"https://graph.facebook.com/me?fields=id,name,email,first_name,last_name,picture&access_token={Uri.EscapeDataString(accessToken)}";
            
            var response = await _httpClient.GetAsync(profileUrl);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();

                logger.LogWarning("Facebook profile request failed: {StatusCode} - {Error}", response.StatusCode, errorContent);
                return OAuthProfileResult.CreateFailure($"Profile request failed: {response.StatusCode}");
            }

            var profile = await response.Content.ReadFromJsonAsync<FacebookUserProfile>();

            if (profile?.id == null)
            {
                logger.LogWarning("Facebook profile response missing user id");
                return OAuthProfileResult.CreateFailure("Invalid profile response");
            }

            return OAuthProfileResult.CreateSuccess(
                providerUserId: profile.id,
                email: profile.email,
                name: profile.name,
                firstName: profile.first_name,
                lastName: profile.last_name,
                pictureUrl: profile.picture?.data?.url,
                locale: null, // Facebook doesn't provide locale in basic fields
                emailVerified: null // Facebook doesn't provide email verification status in basic fields
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Facebook profile retrieval");
            return OAuthProfileResult.CreateFailure("Network error during profile retrieval");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Facebook profile retrieval");
            return OAuthProfileResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<OAuthTokenResult> RefreshProviderTokenAsync(string refreshToken)
    {
        try
        {
            var clientId = configuration["OAuth:Facebook:ClientId"];
            var clientSecret = configuration["OAuth:Facebook:ClientSecret"];

            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                logger.LogError("Facebook OAuth configuration is missing");
                return OAuthTokenResult.CreateFailure("OAuth configuration is missing");
            }

            // Facebook uses a different approach for token refresh - extend the existing token
            var refreshUrl = $"https://graph.facebook.com/oauth/access_token" +
                           $"?grant_type=fb_exchange_token" +
                           $"&client_id={Uri.EscapeDataString(clientId)}" +
                           $"&client_secret={Uri.EscapeDataString(clientSecret)}" +
                           $"&fb_exchange_token={Uri.EscapeDataString(refreshToken)}";

            var refreshResponse = await _httpClient.GetAsync(refreshUrl);

            if (!refreshResponse.IsSuccessStatusCode)
            {
                var errorContent = await refreshResponse.Content.ReadAsStringAsync();
                logger.LogWarning("Facebook token refresh failed: {StatusCode} - {Error}", refreshResponse.StatusCode, errorContent);
                return OAuthTokenResult.CreateFailure($"Token refresh failed: {refreshResponse.StatusCode}");
            }

            var refreshResponseContent = await refreshResponse.Content.ReadAsStringAsync();
            var tokenData = JsonSerializer.Deserialize<FacebookTokenResponse>(refreshResponseContent);

            if (tokenData?.access_token == null)
            {
                logger.LogWarning("Facebook refresh response missing access_token");
                return OAuthTokenResult.CreateFailure("Invalid refresh response");
            }

            var expiresIn = tokenData.expires_in ?? 3600;
            var expiry = DateTime.UtcNow.AddSeconds(expiresIn);

            return OAuthTokenResult.CreateSuccess(
                accessToken: tokenData.access_token,
                accessTokenExpiry: expiry,
                providerRefreshToken: tokenData.access_token,// Facebook uses the new access token as refresh token
                scope: null,
                tokenType: tokenData.token_type ?? "Bearer"
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Facebook token refresh");

            return OAuthTokenResult.CreateFailure("Network error during token refresh");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Facebook token refresh");

            return OAuthTokenResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<ApplicationUserOAuthRefreshToken?> UpdateOrCreateTokenAsync(ApplicationUserID userId, OAuthTokenResult tokenResult)
    {
        try
        {
            var existingOAuthRefreshToken = await context
                .GetQueryable<ApplicationUserOAuthRefreshToken>()
                .FirstOrDefaultAsync(oauthRefreshToken => 
                    oauthRefreshToken.UserId == userId && 
                    oauthRefreshToken.Provider == Provider && 
                    !oauthRefreshToken.IsDeleted);

            var currentUser = await context
                .GetQueryable<ApplicationUser>()
                .FirstAsync(user => user.ID == userId && !user.IsActive);

            if (existingOAuthRefreshToken is not null)
            {
                var updatedOAuthRefreshToken = ApplicationUserOAuthRefreshToken.Create(
                    user: currentUser,
                    provider: OAuthProvider.Facebook,
                    refreshTokenHash: tokenResult.ProviderRefreshToken ?? tokenResult.ProviderAccessToken!,
                    expiresAt: tokenResult.ProviderAccessTokenExpiry ?? DateTime.UtcNow.AddHours(1),
                    scope: tokenResult.Scope
                );

                existingOAuthRefreshToken.Replace(updatedOAuthRefreshToken);

                context.Add(updatedOAuthRefreshToken);

                context.Update(existingOAuthRefreshToken);

                await context.SaveChangesAsync();

                return updatedOAuthRefreshToken;
            }


            var newOAuthRefreshToken = ApplicationUserOAuthRefreshToken.Create(
                user: currentUser,
                provider: OAuthProvider.Google,
                refreshTokenHash: tokenResult.ProviderRefreshToken ?? tokenResult.ProviderAccessToken!, // Facebook uses access token as refresh token
                expiresAt: tokenResult.ProviderAccessTokenExpiry ?? DateTime.UtcNow.AddHours(1), 
                scope: tokenResult.Scope
            );

            context.Add(newOAuthRefreshToken);

            await context.SaveChangesAsync();

            return newOAuthRefreshToken;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error updating/creating Facebook OAuth token for user {UserId}", userId);
            return null;
        }
    }

    // Internal DTOs for Facebook API responses
    private record FacebookTokenResponse(
        string? access_token,
        string? token_type,
        int? expires_in
    );

    private record FacebookUserProfile(
        string? id,
        string? email,
        string? name,
        string? first_name,
        string? last_name,
        FacebookPicture? picture
    );

    private record FacebookPicture(
        FacebookPictureData? data
    );

    private record FacebookPictureData(
        string? url
    );
}
