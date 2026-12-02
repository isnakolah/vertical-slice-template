using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class TokenManagementJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Token journey: Login → Access Resources → Refresh Token → Continue Access → Logout")]
    public async Task TokenManagement_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        // Step 1: Create user and get initial tokens
        string initialToken = await Client.CreateSoloUser(
            email: userCredentials.Email,
            password: userCredentials.Password
        );
        
        initialToken.Should().NotBeNullOrWhiteSpace();

        // Step 2: Login to get both access and refresh tokens
        HttpResponseMessage loginResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: userCredentials
        );
        
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        LoginResponseDTO? authResponse = await loginResponse.Content.ReadResourceAsync<LoginResponseDTO>();
        
        authResponse.Should().NotBeNull();
        authResponse!.AccessToken.Should().NotBeNullOrWhiteSpace();
        authResponse.RefreshToken.Should().NotBeNullOrWhiteSpace();
        
        // Step 3: Access protected resource with access token
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authResponse.AccessToken);

        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.Current);
        profileResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        // Step 4: Refresh the access token using refresh token
        var refreshRequest = new { RefreshToken = authResponse.RefreshToken };
        HttpResponseMessage refreshResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Refresh,
            value: refreshRequest
        );
        
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        LoginResponseDTO? newAuthResponse = await refreshResponse.Content.ReadResourceAsync<LoginResponseDTO>();
        
        newAuthResponse.Should().NotBeNull();
        newAuthResponse!.AccessToken.Should().NotBeNullOrWhiteSpace();
        newAuthResponse.RefreshToken.Should().NotBeNullOrWhiteSpace();
        
        // Tokens should be different (rotated)
        newAuthResponse.AccessToken.Should().NotBe(authResponse.AccessToken);
        newAuthResponse.RefreshToken.Should().NotBe(authResponse.RefreshToken);
        
        // Step 5: Continue accessing resources with new token
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", newAuthResponse.AccessToken);

        HttpResponseMessage profileResponse2 = await Client.GetAsync(Routes.Users.Current);
        profileResponse2.StatusCode.Should().Be(HttpStatusCode.OK);

        // Step 6: Logout and invalidate tokens
        HttpResponseMessage logoutResponse = await Client.PostAsync(Routes.Auth.Logout, null);
        logoutResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Step 7: The session can't be renewed, though the access token works until it expires
        HttpResponseMessage refreshAfterLogoutResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Refresh,
            value: new { RefreshToken = newAuthResponse.RefreshToken }
        );
        refreshAfterLogoutResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        HttpResponseMessage profileAfterLogoutResponse = await Client.GetAsync(Routes.Users.Current);
        profileAfterLogoutResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "Token journey: Refresh token fails with invalid token")]
    public async Task TokenManagement_RefreshWithInvalidToken_ShouldFail()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        // Create user and login
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        string loginToken = await Client.LoginAsync(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", loginToken);
        
        // Act: Attempt to refresh with invalid token
        var invalidRefreshRequest = new { RefreshToken = "invalid-refresh-token" };
        HttpResponseMessage refreshResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Refresh,
            value: invalidRefreshRequest
        );
        
        // Assert
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "Token journey: Old refresh token cannot be reused after rotation")]
    public async Task TokenManagement_OldRefreshTokenReuse_ShouldFail()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        // Create user and get initial tokens
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        HttpResponseMessage loginResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: userCredentials
        );

        LoginResponseDTO? authResponse = await loginResponse.Content.ReadResourceAsync<LoginResponseDTO>();
        string originalRefreshToken = authResponse!.RefreshToken;
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authResponse.AccessToken);
        
        // Act 1: Refresh token successfully (should rotate the refresh token)
        var refreshRequest = new { RefreshToken = originalRefreshToken };
        HttpResponseMessage refreshResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Refresh,
            value: refreshRequest
        );
        
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act 2: Attempt to reuse the old refresh token
        HttpResponseMessage reuseResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Refresh,
            value: refreshRequest
        );
        
        // Assert: Old refresh token should be rejected
        reuseResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
