using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Tests.Integration.Features.Auth;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class RefreshAccessTokenCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "RefreshAccessTokenCommand: Valid refresh token returns new tokens")]
    public async Task RefreshAccessToken_ValidToken_ReturnsNewTokens()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        // Login to get refresh token
        HttpResponseMessage loginResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: userCredentials
        );
        LoginResponseDTO? authResponse = await loginResponse.Content.ReadDataAsync<LoginResponseDTO>();
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authResponse!.AccessToken);

        // Act
        HttpResponseMessage refreshResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.RefreshAccessToken,
            value: new { RefreshToken = authResponse.RefreshToken }
        );
        
        // Assert
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        LoginResponseDTO? newAuthResponse = await refreshResponse.Content.ReadDataAsync<LoginResponseDTO>();
        newAuthResponse.Should().NotBeNull();
        newAuthResponse!.AccessToken.Should().NotBeNullOrWhiteSpace();
        newAuthResponse.RefreshToken.Should().NotBeNullOrWhiteSpace();
        newAuthResponse.AccessToken.Should().NotBe(authResponse.AccessToken);
    }
    
    [Fact(DisplayName = "RefreshAccessTokenCommand: Only a hash of the token is stored")]
    public async Task RefreshToken_IsStoredHashed()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        LoginResponseDTO authResponse = await Client.LoginWithDetailsAsync(userCredentials.Email, userCredentials.Password);

        using IServiceScope scope = _factory.Services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        bool storedAsIssued = await dbContext
            .GetQueryable<ApplicationUserRefreshToken>()
            .AnyAsync(token => token.TokenHash == authResponse.RefreshToken);

        storedAsIssued.Should().BeFalse();
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: an unknown refresh token returns a 400 problem, auth.refresh_token_invalid, naming refreshToken")]
    public async Task RefreshAccessToken_InvalidToken_ReturnsUnauthorized()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Act
        HttpResponseMessage refreshResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.RefreshAccessToken,
            value: new { RefreshToken = "invalid-refresh-token" }
        );
        
        // Assert: still a 400, as before errors were values, now with the field at fault.
        JsonElement problem = await refreshResponse.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.refresh_token_invalid");

        problem.GetProperty("errors").GetProperty("refreshToken")[0].GetString().Should().Be("Invalid or expired refresh token.");
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: a refresh token can be redeemed once; reusing it returns auth.refresh_token_invalid")]
    public async Task RefreshAccessToken_RotatedToken_CannotBeReused()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        LoginResponseDTO authResponse = await Client.LoginWithDetailsAsync(userCredentials.Email, userCredentials.Password);
        Client.SetBearerToken(authResponse.AccessToken);

        HttpResponseMessage first = await Client.PutAsJsonAsync(Routes.Users.RefreshAccessToken, new { RefreshToken = authResponse.RefreshToken });
        HttpResponseMessage reuse = await Client.PutAsJsonAsync(Routes.Users.RefreshAccessToken, new { RefreshToken = authResponse.RefreshToken });

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        await reuse.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.refresh_token_invalid");
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: another user's refresh token returns auth.refresh_token_invalid")]
    public async Task RefreshAccessToken_OtherUsersToken_ReturnsInvalid()
    {
        LoginWithEmailPasswordRequestDTO owner = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(owner.Email, owner.Password);
        LoginResponseDTO ownerSession = await Client.LoginWithDetailsAsync(owner.Email, owner.Password);

        HttpClient other = _factory.CreateClient();
        LoginWithEmailPasswordRequestDTO otherCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        other.SetBearerToken(await other.CreateSoloUser(otherCredentials.Email, otherCredentials.Password));

        HttpResponseMessage response = await other.PutAsJsonAsync(Routes.Users.RefreshAccessToken, new { RefreshToken = ownerSession.RefreshToken });

        await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.refresh_token_invalid");
    }
}
