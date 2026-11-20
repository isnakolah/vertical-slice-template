using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class RefreshAccessTokenCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "RefreshAccessTokenCommand: Valid refresh token returns new tokens")]
    public async Task RefreshAccessToken_ValidToken_ReturnsNewTokens()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        // Login to get refresh token
        var loginResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: userCredentials
        );
        var authResponse = await loginResponse.Content.ReadDataAsync<LoginResponseDto>();
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authResponse!.AccessToken);
        
        // Act
        var refreshResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.RefreshAccessToken,
            value: new { RefreshToken = authResponse.RefreshToken }
        );
        
        // Assert
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var newAuthResponse = await refreshResponse.Content.ReadDataAsync<LoginResponseDto>();
        newAuthResponse.Should().NotBeNull();
        newAuthResponse!.AccessToken.Should().NotBeNullOrWhiteSpace();
        newAuthResponse.RefreshToken.Should().NotBeNullOrWhiteSpace();
        newAuthResponse.AccessToken.Should().NotBe(authResponse.AccessToken);
    }
    
    [Fact(DisplayName = "RefreshAccessTokenCommand: Only a hash of the token is stored")]
    public async Task RefreshToken_IsStoredHashed()
    {
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        var authResponse = await Client.LoginWithDetailsAsync(userCredentials.Email, userCredentials.Password);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        var storedAsIssued = await dbContext
            .GetQueryable<ApplicationUserRefreshToken>()
            .AnyAsync(token => token.TokenHash == authResponse.RefreshToken);

        storedAsIssued.Should().BeFalse();
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: Invalid refresh token returns bad request")]
    public async Task RefreshAccessToken_InvalidToken_ReturnsUnauthorized()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        // Act
        var refreshResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.RefreshAccessToken,
            value: new { RefreshToken = "invalid-refresh-token" }
        );
        
        // Assert
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
