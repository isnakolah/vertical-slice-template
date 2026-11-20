using System.Text.Json;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// Google OAuth service implementation for handling authentication with Google.
/// </summary>
public sealed class GoogleOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<GoogleOAuthService> logger,
        IApplicationDbContext context
    ) : IoAuthProviderService
{
    private readonly HttpClient _httpClient = httpClientFactory.CreateClient(nameof(Provider));

    private static OAuthProvider Provider => OAuthProvider.Google;

    public async Task<OAuthTokenResult> ExchangeCodeAsync(OAuthCodeDto codeDto)
    {
        try
        {
            var clientId = configuration["OAuth:Google:ClientId"];
            var clientSecret = configuration["OAuth:Google:ClientSecret"];

            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                logger.LogError("Google OAuth configuration is missing");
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

            if (!string.IsNullOrEmpty(codeDto.CodeVerifier))
            {
                tokenRequestParams["code_verifier"] = codeDto.CodeVerifier;
            }

            var tokenContent = new FormUrlEncodedContent(tokenRequestParams);
            var tokenResponse = await _httpClient.PostAsync("https://oauth2.googleapis.com/token", tokenContent);

            if (!tokenResponse.IsSuccessStatusCode)
            {
                var errorContent = await tokenResponse.Content.ReadAsStringAsync();
                logger.LogWarning("Google token exchange failed: {StatusCode} - {Error}", tokenResponse.StatusCode, errorContent);
                return OAuthTokenResult.CreateFailure($"Token exchange failed: {tokenResponse.StatusCode}");
            }

            var tokenResponseContent = await tokenResponse.Content.ReadAsStringAsync();
            var tokenData = JsonSerializer.Deserialize<GoogleTokenResponse>(tokenResponseContent);

            if (tokenData?.AccessToken == null)
            {
                logger.LogWarning("Google token response missing access_token");
                return OAuthTokenResult.CreateFailure("Invalid token response");
            }

            var expiresIn = tokenData.ExpiresIn ?? 3600;
            var expiry = DateTime.UtcNow.AddSeconds(expiresIn);

            return OAuthTokenResult.CreateSuccess(
                accessToken: tokenData.AccessToken,
                providerRefreshToken: tokenData.RefreshToken,
                accessTokenExpiry: expiry,
                scope: tokenData.Scope,
                tokenType: tokenData.TokenType ?? "Bearer"
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Google token exchange");
            return OAuthTokenResult.CreateFailure("Network error during token exchange");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Google token exchange");
            return OAuthTokenResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<OAuthProfileResult> GetProfileAsync(string accessToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v2/userinfo");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                logger.LogWarning("Google profile request failed: {StatusCode} - {Error}", response.StatusCode, errorContent);
                return OAuthProfileResult.CreateFailure($"Profile request failed: {response.StatusCode}");
            }

            var profileContent = await response.Content.ReadAsStringAsync();
            var profileData = JsonSerializer.Deserialize<GoogleUserProfile>(profileContent);

            if (profileData?.Id == null)
            {
                logger.LogWarning("Google profile response missing user id");
                return OAuthProfileResult.CreateFailure("Invalid profile response");
            }

            return OAuthProfileResult.CreateSuccess(
                providerUserId: profileData.Id,
                email: profileData.Email,
                name: profileData.Name,
                firstName: profileData.GivenName,
                lastName: profileData.FamilyName,
                pictureUrl: profileData.Picture,
                locale: profileData.Locale,
                emailVerified: profileData.VerifiedEmail
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Google profile retrieval");
            return OAuthProfileResult.CreateFailure("Network error during profile retrieval");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Google profile retrieval");
            return OAuthProfileResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<OAuthTokenResult> RefreshProviderTokenAsync(string refreshToken)
    {
        try
        {
            var clientId = configuration["OAuth:Google:ClientId"];
            var clientSecret = configuration["OAuth:Google:ClientSecret"];

            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                logger.LogError("Google OAuth configuration is missing");
                return OAuthTokenResult.CreateFailure("OAuth configuration is missing");
            }

            var refreshRequestParams = new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret
            };

            var refreshContent = new FormUrlEncodedContent(refreshRequestParams);
            var refreshResponse = await _httpClient.PostAsync("https://oauth2.googleapis.com/token", refreshContent);

            if (!refreshResponse.IsSuccessStatusCode)
            {
                var errorContent = await refreshResponse.Content.ReadAsStringAsync();
                logger.LogWarning("Google token refresh failed: {StatusCode} - {Error}", refreshResponse.StatusCode, errorContent);
                return OAuthTokenResult.CreateFailure($"Token refresh failed: {refreshResponse.StatusCode}");
            }

            var googleRefreshTokenResponse = await refreshResponse.Content.ReadFromJsonAsync<GoogleTokenResponse>();

            if (googleRefreshTokenResponse?.AccessToken == null)
            {
                logger.LogWarning("Google refresh response missing access_token");
                return OAuthTokenResult.CreateFailure("Invalid refresh response");
            }

            var expiresIn = googleRefreshTokenResponse.ExpiresIn ?? 3600;
            var expiry = DateTime.UtcNow.AddSeconds(expiresIn);

            return OAuthTokenResult.CreateSuccess(
                accessToken: googleRefreshTokenResponse.AccessToken,
                accessTokenExpiry: expiry,
                providerRefreshToken: googleRefreshTokenResponse.RefreshToken ?? refreshToken,
                scope: googleRefreshTokenResponse.Scope,
                tokenType: googleRefreshTokenResponse.TokenType ?? "Bearer"
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during Google token refresh");
            return OAuthTokenResult.CreateFailure("Network error during token refresh");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during Google token refresh");
            return OAuthTokenResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<ApplicationUserOAuthRefreshToken?> UpdateOrCreateTokenAsync(ApplicationUserId userId, OAuthTokenResult tokenResult)
    {
        try
        {
            var existingToken = await context.GetQueryable<ApplicationUserOAuthRefreshToken>()
                .FirstOrDefaultAsync(t => t.UserId == userId && t.Provider == Provider && !t.IsDeleted);

            var currentUser = await context.GetQueryable<ApplicationUser>()
                .FirstAsync(user => user.Id == userId && user.IsActive);

            var refreshTokenHash = tokenResult.ProviderRefreshToken ?? tokenResult.ProviderAccessToken!;
            var expiresAt = tokenResult.ProviderAccessTokenExpiry ?? DateTime.UtcNow.AddHours(1);

            if (existingToken != null)
            {
                var updatedToken = ApplicationUserOAuthRefreshToken.Create(
                    user: currentUser,
                    provider: OAuthProvider.Google,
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
                provider: OAuthProvider.Google,
                refreshTokenHash: refreshTokenHash,
                expiresAt: expiresAt,
                scope: tokenResult.Scope);

            context.Add(newToken);
            await context.SaveChangesAsync();
            return newToken;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error updating/creating Google OAuth token for user {UserId}", userId);
            return null;
        }
    }

    // Internal DTOs for Google API responses
    private record GoogleTokenResponse(
        string? AccessToken,
        string? TokenType,
        int? ExpiresIn,
        string? RefreshToken,
        string? Scope
    );

    private record GoogleUserProfile(
        string? Id,
        string? Email,
        bool? VerifiedEmail,
        string? Name,
        string? GivenName,
        string? FamilyName,
        string? Picture,
        string? Locale
    );
}
