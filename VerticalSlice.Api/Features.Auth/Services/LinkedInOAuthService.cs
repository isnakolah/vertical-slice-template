using System.Text.Json;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// LinkedIn OAuth service implementation for handling authentication with LinkedIn.
/// </summary>
public sealed class LinkedInOAuthService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<LinkedInOAuthService> logger,
        IApplicationDbContext context
    ) : IoAuthProviderService
{
    private readonly HttpClient _httpClient = httpClientFactory.CreateClient(nameof(Provider));

    private static OAuthProvider Provider => OAuthProvider.LinkedIn;

    public async Task<OAuthTokenResult> ExchangeCodeAsync(OAuthCodeDTO codeDTO)
    {
        try
        {
            var clientId = configuration["OAuth:LinkedIn:ClientId"];
            var clientSecret = configuration["OAuth:LinkedIn:ClientSecret"];

            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                logger.LogError("LinkedIn OAuth configuration is missing");
                return OAuthTokenResult.CreateFailure("OAuth configuration is missing");
            }

            var tokenRequestParams = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = codeDTO.Code,
                ["redirect_uri"] = codeDTO.RedirectUri,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret
            };

            var tokenContent = new FormUrlEncodedContent(tokenRequestParams);
            var tokenResponse = await _httpClient.PostAsync("https://www.linkedin.com/oauth/v2/accessToken", tokenContent);

            if (!tokenResponse.IsSuccessStatusCode)
            {
                var errorContent = await tokenResponse.Content.ReadAsStringAsync();
                logger.LogWarning("LinkedIn token exchange failed: {StatusCode} - {Error}", tokenResponse.StatusCode, errorContent);
                return OAuthTokenResult.CreateFailure($"Token exchange failed: {tokenResponse.StatusCode}");
            }

            var tokenResponseContent = await tokenResponse.Content.ReadAsStringAsync();
            var tokenData = JsonSerializer.Deserialize<LinkedInTokenResponse>(tokenResponseContent);

            if (tokenData?.AccessToken == null)
            {
                logger.LogWarning("LinkedIn token response missing access_token");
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
            logger.LogError(ex, "HTTP error during LinkedIn token exchange");
            return OAuthTokenResult.CreateFailure("Network error during token exchange");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during LinkedIn token exchange");
            return OAuthTokenResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<OAuthProfileResult> GetProfileAsync(string accessToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.linkedin.com/v2/people/~:(id,firstName,lastName,profilePicture(displayImage~:playableStreams))");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                logger.LogWarning("LinkedIn profile request failed: {StatusCode} - {Error}", response.StatusCode, errorContent);
                return OAuthProfileResult.CreateFailure($"Profile request failed: {response.StatusCode}");
            }

            var profileContent = await response.Content.ReadAsStringAsync();
            var profileData = JsonSerializer.Deserialize<LinkedInUserProfile>(profileContent);

            if (profileData?.Id == null)
            {
                logger.LogWarning("LinkedIn profile response missing user id");
                return OAuthProfileResult.CreateFailure("Invalid profile response");
            }

            string? email = null;
            try
            {
                using var emailRequest = new HttpRequestMessage(HttpMethod.Get, "https://api.linkedin.com/v2/emailAddress?q=members&projection=(elements*(handle~))");
                emailRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

                var emailResponse = await _httpClient.SendAsync(emailRequest);
                if (emailResponse.IsSuccessStatusCode)
                {
                    var emailContent = await emailResponse.Content.ReadAsStringAsync();
                    var emailData = JsonSerializer.Deserialize<LinkedInEmailResponse>(emailContent);
                    email = emailData?.Elements?.FirstOrDefault()?.Handle?.EmailAddress;
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to retrieve LinkedIn email");
            }

            var firstName = profileData.FirstName?.Localized?.GetValueOrDefault("en_US");
            var lastName = profileData.LastName?.Localized?.GetValueOrDefault("en_US");
            var fullName = $"{firstName} {lastName}".Trim();

            return OAuthProfileResult.CreateSuccess(
                providerUserId: profileData.Id,
                email: email,
                name: fullName,
                firstName: firstName,
                lastName: lastName
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during LinkedIn profile retrieval");
            return OAuthProfileResult.CreateFailure("Network error during profile retrieval");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during LinkedIn profile retrieval");
            return OAuthProfileResult.CreateFailure("An unexpected error occurred");
        }
    }

    public async Task<OAuthTokenResult> RefreshProviderTokenAsync(string refreshToken)
    {
        try
        {
            var clientId = configuration["OAuth:LinkedIn:ClientId"];
            var clientSecret = configuration["OAuth:LinkedIn:ClientSecret"];

            if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(clientSecret))
            {
                logger.LogError("LinkedIn OAuth configuration is missing");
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
            var refreshResponse = await _httpClient.PostAsync("https://www.linkedin.com/oauth/v2/accessToken", refreshContent);

            if (!refreshResponse.IsSuccessStatusCode)
            {
                var errorContent = await refreshResponse.Content.ReadAsStringAsync();
                logger.LogWarning("LinkedIn token refresh failed: {StatusCode} - {Error}", refreshResponse.StatusCode, errorContent);
                return OAuthTokenResult.CreateFailure($"Token refresh failed: {refreshResponse.StatusCode}");
            }

            var refreshResponseContent = await refreshResponse.Content.ReadAsStringAsync();
            var tokenData = JsonSerializer.Deserialize<LinkedInTokenResponse>(refreshResponseContent);

            if (tokenData?.AccessToken == null)
            {
                logger.LogWarning("LinkedIn refresh response missing access_token");
                return OAuthTokenResult.CreateFailure("Invalid refresh response");
            }

            var expiresIn = tokenData.ExpiresIn ?? 3600;
            var expiry = DateTime.UtcNow.AddSeconds(expiresIn);

            return OAuthTokenResult.CreateSuccess(
                accessToken: tokenData.AccessToken,
                providerRefreshToken: tokenData.RefreshToken ?? refreshToken,
                accessTokenExpiry: expiry,
                scope: tokenData.Scope,
                tokenType: tokenData.TokenType ?? "Bearer"
            );
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "HTTP error during LinkedIn token refresh");
            return OAuthTokenResult.CreateFailure("Network error during token refresh");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during LinkedIn token refresh");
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
                    provider: OAuthProvider.LinkedIn,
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
                provider: OAuthProvider.LinkedIn,
                refreshTokenHash: refreshTokenHash,
                expiresAt: expiresAt,
                scope: tokenResult.Scope);

            context.Add(newToken);
            await context.SaveChangesAsync();
            return newToken;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error updating/creating LinkedIn OAuth token for user {UserId}", userId);
            return null;
        }
    }

    // Internal DTOs for LinkedIn API responses
    private record LinkedInTokenResponse(
        string? AccessToken,
        string? TokenType,
        int? ExpiresIn,
        string? RefreshToken,
        string? Scope
    );

    private record LinkedInUserProfile(
        string? Id,
        LinkedInLocalizedString? FirstName,
        LinkedInLocalizedString? LastName
    );

    private record LinkedInLocalizedString(
        Dictionary<string, string>? Localized
    );

    private record LinkedInEmailResponse(
        LinkedInEmailElement[]? Elements
    );

    private record LinkedInEmailElement(
        LinkedInEmailHandle? Handle
    );

    private record LinkedInEmailHandle(
        string? EmailAddress
    );
}
