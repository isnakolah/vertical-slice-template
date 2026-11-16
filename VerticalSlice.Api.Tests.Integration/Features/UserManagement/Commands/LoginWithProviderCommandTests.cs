using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Enums;
using Xunit.Abstractions;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

/// <summary>
/// Integration tests for LoginWithProviderCommand endpoint.
/// Tests the actual API endpoint against real OAuth provider environments.
/// </summary>
[Collection("Integration Tests")]
public class LoginWithProviderCommandTests(
        CustomWebApplicationFactory factory,
        ITestOutputHelper testOutputHelper
    ) : IntegrationTestBase(factory)
{
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    [Theory(DisplayName = "LoginWithProviderCommand: Should authenticate successfully with valid OAuth authorization code")]
    [InlineData(OAuthProvider.Google)]
    [InlineData(OAuthProvider.Facebook)]
    [InlineData(OAuthProvider.Twitter)]
    [InlineData(OAuthProvider.Instagram)]
    [InlineData(OAuthProvider.LinkedIn)]
    public async Task LoginWithProviderCommand_ValidAuthCode_ReturnsSuccessfulAuthentication(OAuthProvider provider)
    {
        // Skip test if provider is not configured with real credentials
        if (!IsProviderConfigured(provider))
        {
            testOutputHelper.WriteLine($"⏭️  Skipping {provider} - not configured with real credentials");
            return;
        }

        // Arrange
        testOutputHelper.WriteLine($"🚀 Testing LoginWithProviderCommand for {provider}");
        
        var authCode = GetTestAuthCode(provider);
        var redirectUri = GetTestRedirectUri(provider);
        
        var loginRequest = new LoginWithProviderRequestDTO
        {
            Code = authCode,
            RedirectUri = redirectUri,
            Scope = GetTestScopes(provider),
            Permissions = GetTestPermissions(provider),
            CodeVerifier = provider == OAuthProvider.Twitter ? GenerateCodeVerifier() : null,
            State = $"test_state_{provider}_{DateTime.UtcNow.Ticks}"
        };

        var endpoint = Routes.Users.LoginWithProvider.Replace("{provider}", provider.ToString().ToLower());
        
        testOutputHelper.WriteLine($"📤 POST {endpoint}");
        testOutputHelper.WriteLine($"📋 Request: {JsonSerializer.Serialize(loginRequest, new JsonSerializerOptions { WriteIndented = true })}");

        // Act
        var response = await Client.PostAsJsonAsync(endpoint, loginRequest);

        // Assert
        var responseContent = await response.Content.ReadAsStringAsync();
        testOutputHelper.WriteLine($"📥 Status: {response.StatusCode}");
        testOutputHelper.WriteLine($"📄 Response: {responseContent}");

        response.StatusCode.Should().Be(HttpStatusCode.OK, 
            $"LoginWithProviderCommand should return 200 OK for {provider}. Response: {responseContent}");

        var apiResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDTO>>(JsonSerializerOptions.Web);

        // Validate command response structure
        apiResponse.Should().NotBeNull("Command response should not be null");
        apiResponse.Success.Should().BeTrue("Command should indicate success");
        apiResponse.Message.Should().NotBeNullOrWhiteSpace("Success message should be present");
        apiResponse.Errors.Should().BeEmpty("Command should not return errors on success");
        apiResponse.Timestamp.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

        var authData = apiResponse.Data;
        authData.Should().NotBeNull("Authentication data should be returned");
        authData.AccessToken.Should().NotBeNullOrWhiteSpace("Access token should be generated");
        authData.RefreshToken.Should().NotBeNullOrWhiteSpace("Refresh token should be generated");
        authData.AuthTokenExpiry.Should().BeAfter(DateTime.UtcNow, "Access token should not be expired");
        authData.RefreshTokenExpiry.Should().BeAfter(DateTime.UtcNow, "Refresh token should not be expired");
        authData.RefreshTokenExpiry.Should().BeAfter(authData.AuthTokenExpiry, "Refresh token should last longer than access token");

        var user = authData.User;
        user.Should().NotBeNull("User information should be included");
        user.Email.Should().NotBeNullOrWhiteSpace("User email should be present");
        user.FirstName.Should().NotBeNullOrWhiteSpace("User first name should be present");
        user.LastName.Should().NotBeNullOrWhiteSpace("User last name should be present");
        user.IsActive.Should().BeTrue("User should be active");
        user.ID.Should().NotBeNull("User ID should be assigned");

        testOutputHelper.WriteLine($"✅ LoginWithProviderCommand test passed for {provider}");
        testOutputHelper.WriteLine($"👤 User: {user.FirstName} {user.LastName} ({user.Email})");
    }

    [Theory(DisplayName = "LoginWithProviderCommand: Should return unauthorized with invalid authorization code")]
    [InlineData(OAuthProvider.Google)]
    [InlineData(OAuthProvider.Facebook)]
    [InlineData(OAuthProvider.Twitter)]
    [InlineData(OAuthProvider.Instagram)]
    [InlineData(OAuthProvider.LinkedIn)]
    public async Task LoginWithProviderCommand_InvalidAuthCode_ReturnsUnauthorized(OAuthProvider provider)
    {
        // Skip test if provider is not configured
        if (!IsProviderConfigured(provider))
        {
            testOutputHelper.WriteLine($"⏭️  Skipping {provider} - not configured");
            return;
        }

        // Arrange
        var loginRequest = new LoginWithProviderRequestDTO
        {
            Code = "invalid_authorization_code_12345",
            RedirectUri = GetTestRedirectUri(provider),
            Scope = GetTestScopes(provider),
            Permissions = GetTestPermissions(provider),
            State = $"test_invalid_{provider}"
        };

        var endpoint = Routes.Users.LoginWithProvider.Replace("{provider}", provider.ToString().ToLower());
        
        testOutputHelper.WriteLine($"🚫 Testing invalid auth code for {provider}");

        // Act
        var response = await Client.PostAsJsonAsync(endpoint, loginRequest);

        // Assert
        var responseContent = await response.Content.ReadAsStringAsync();
        testOutputHelper.WriteLine($"📥 Status: {response.StatusCode}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, 
            $"LoginWithProviderCommand should return 401 for invalid auth code");

        var apiResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDTO>>(JsonSerializerOptions.Web);

        apiResponse.Should().NotBeNull();
        apiResponse.Success.Should().BeFalse();
        apiResponse.Data.Should().BeNull();
        apiResponse.Errors.Should().NotBeEmpty();
        
        testOutputHelper.WriteLine($"✅ Invalid auth code test passed for {provider}");
    }

    [Theory(DisplayName = "LoginWithProviderCommand: Should return bad request with empty authorization code")]
    [InlineData(OAuthProvider.Google)]
    [InlineData(OAuthProvider.Facebook)]
    [InlineData(OAuthProvider.Twitter)]
    [InlineData(OAuthProvider.Instagram)]
    [InlineData(OAuthProvider.LinkedIn)]
    public async Task LoginWithProviderCommand_EmptyAuthCode_ReturnsBadRequest(OAuthProvider provider)
    {
        // Skip test if provider is not configured
        if (!IsProviderConfigured(provider))
        {
            testOutputHelper.WriteLine($"⏭️  Skipping {provider} - not configured");
            return;
        }

        // Arrange
        var loginRequest = new LoginWithProviderRequestDTO
        {
            Code = "", // Empty code should trigger validation error
            RedirectUri = GetTestRedirectUri(provider),
            State = $"test_empty_code_{provider}"
        };

        var endpoint = Routes.Users.LoginWithProvider.Replace("{provider}", provider.ToString().ToLower());
        
        testOutputHelper.WriteLine($"❌ Testing empty auth code for {provider}");

        // Act
        var response = await Client.PostAsJsonAsync(endpoint, loginRequest);

        // Assert
        var responseContent = await response.Content.ReadAsStringAsync();
        testOutputHelper.WriteLine($"📥 Status: {response.StatusCode}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest,
            $"LoginWithProviderCommand should return 400 for empty auth code");

        var apiResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDTO>>(JsonSerializerOptions.Web);

        apiResponse.Should().NotBeNull();
        apiResponse.Success.Should().BeFalse();
        apiResponse.Data.Should().BeNull();
        apiResponse.Errors.Should().NotBeEmpty();

        testOutputHelper.WriteLine($"✅ Empty auth code test passed for {provider}");
    }

    [Theory(DisplayName = "LoginWithProviderCommand: Should return bad request with invalid redirect URI")]
    [InlineData(OAuthProvider.Google)]
    [InlineData(OAuthProvider.Facebook)]
    [InlineData(OAuthProvider.Twitter)]
    [InlineData(OAuthProvider.Instagram)]
    [InlineData(OAuthProvider.LinkedIn)]
    public async Task LoginWithProviderCommand_InvalidRedirectUri_ReturnsBadRequest(OAuthProvider provider)
    {
        // Skip test if provider is not configured
        if (!IsProviderConfigured(provider))
        {
            testOutputHelper.WriteLine($"⏭️  Skipping {provider} - not configured");
            return;
        }

        // Arrange
        var loginRequest = new LoginWithProviderRequestDTO
        {
            Code = "dummy_code_12345",
            RedirectUri = "not-a-valid-uri", // Invalid URI format
            State = $"test_invalid_uri_{provider}"
        };

        var endpoint = Routes.Users.LoginWithProvider.Replace("{provider}", provider.ToString().ToLower());
        
        testOutputHelper.WriteLine($"❌ Testing invalid redirect URI for {provider}");

        // Act
        var response = await Client.PostAsJsonAsync(endpoint, loginRequest);

        // Assert
        var responseContent = await response.Content.ReadAsStringAsync();
        testOutputHelper.WriteLine($"📥 Status: {response.StatusCode}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest,
            $"LoginWithProviderCommand should return 400 for invalid redirect URI");

        testOutputHelper.WriteLine($"✅ Invalid redirect URI test passed for {provider}");
    }

    [Fact(DisplayName = "LoginWithProviderCommand: Should return bad request for unsupported provider")]
    public async Task LoginWithProviderCommand_UnsupportedProvider_ReturnsBadRequest()
    {
        // Arrange
        var loginRequest = new LoginWithProviderRequestDTO
        {
            Code = "dummy_code_12345",
            RedirectUri = "http://localhost:3000/callback",
            State = "test_unsupported_provider"
        };

        var endpoint = "/api/users/login/provider/unsupportedprovider";
        
        testOutputHelper.WriteLine($"🚫 Testing unsupported provider");

        // Act
        var response = await Client.PostAsJsonAsync(endpoint, loginRequest);

        // Assert
        var responseContent = await response.Content.ReadAsStringAsync();
        testOutputHelper.WriteLine($"📥 Status: {response.StatusCode}");

        // The route can't bind the provider, so this is rejected before any handler runs and has no body.
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        testOutputHelper.WriteLine($"✅ Unsupported provider test passed");
    }

    private bool IsProviderConfigured(OAuthProvider provider)
    {
        var clientId = _configuration[$"OAuth:{provider}:ClientId"];
        var clientSecret = _configuration[$"OAuth:{provider}:ClientSecret"];
        
        return !string.IsNullOrWhiteSpace(clientId) && 
               !clientId.Contains("YOUR_") && 
               !string.IsNullOrWhiteSpace(clientSecret) && 
               !clientSecret.Contains("YOUR_");
    }

    private string GetTestRedirectUri(OAuthProvider provider)
    {
        return _configuration[$"OAuth:{provider}:TestRedirectUri"] ?? 
               $"http://localhost:3000/auth/{provider.ToString().ToLower()}/callback";
    }

    private string? GetTestScopes(OAuthProvider provider)
    {
        var scopes = _configuration.GetSection($"OAuth:{provider}:TestScopes").Get<string[]>();
        return scopes != null ? string.Join(" ", scopes) : null;
    }

    private string[]? GetTestPermissions(OAuthProvider provider)
    {
        return _configuration.GetSection($"OAuth:{provider}:TestPermissions").Get<string[]>();
    }

    private string GenerateCodeVerifier()
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~";
        var random = new Random();
        return new string(Enumerable.Repeat(chars, 128)
            .Select(s => s[random.Next(s.Length)]).ToArray());
    }

    /// <summary>
    /// Gets a test authorization code for the specified provider.
    /// In a real test environment, replace this with actual OAuth provider integration.
    /// You can either:
    /// 1. Use pre-generated test codes from provider test consoles
    /// 2. Implement automated OAuth flows
    /// 3. Use provider-specific test endpoints
    /// </summary>
    private string GetTestAuthCode(OAuthProvider provider)
    {
        // Check for pre-configured test tokens first
        var testToken = _configuration[$"TestTokens:{provider}:AuthCode"];
        if (!string.IsNullOrWhiteSpace(testToken))
        {
            testOutputHelper.WriteLine($"✅ Using pre-configured test token for {provider}");
            return testToken;
        }

        // Generate realistic test codes for demonstration
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var random = new Random().Next(100000, 999999);
        
        return provider switch
        {
            OAuthProvider.Google => $"4/{Guid.NewGuid():N}",
            OAuthProvider.Facebook => $"AQD{Guid.NewGuid():N}#{timestamp}",
            OAuthProvider.Twitter => $"tw_{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{timestamp}_{random}"))}",
            OAuthProvider.Instagram => $"ig_{timestamp}_{random}",
            OAuthProvider.LinkedIn => $"li_{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{timestamp}_{random}"))}",
            _ => $"{provider}_test_code_{timestamp}_{random}"
        };
    }
}
