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
            requestUri: Routes.Auth.Login,
            value: userCredentials
        );
        LoginResponseDTO? authResponse = await loginResponse.Content.ReadResourceAsync<LoginResponseDTO>();
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", authResponse!.AccessToken);

        // Act
        HttpResponseMessage refreshResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Refresh,
            value: new { RefreshToken = authResponse.RefreshToken }
        );
        
        // Assert
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        LoginResponseDTO? newAuthResponse = await refreshResponse.Content.ReadResourceAsync<LoginResponseDTO>();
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

    [Theory(DisplayName = "RefreshAccessTokenCommand: an unknown or malformed refresh token returns a 401 problem, auth.invalid_refresh_token")]
    [InlineData("invalid-refresh-token")]
    [InlineData("abc")]
    public async Task RefreshAccessToken_InvalidToken_ReturnsUnauthorized(string refreshToken)
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = refreshToken });

        await response.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_refresh_token");
        response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer");
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: it needs no access token, and returns a Bearer token object the API accepts")]
    public async Task RefreshAccessToken_WithoutAccessToken_Succeeds()
    {
        LoginResponseDTO session = await SignUp();

        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = session.RefreshToken });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement tokens = await response.Content.ReadFromJsonAsync<JsonElement>();
        tokens.GetProperty("tokenType").GetString().Should().Be("Bearer");
        tokens.GetProperty("expiresIn").GetInt32().Should().BePositive().And.Be(session.ExpiresIn);

        Client.SetBearerToken(tokens.GetProperty("accessToken").GetString()!);
        (await Client.GetAsync(Routes.Users.Current)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: a refresh token can be redeemed once; reusing it returns auth.invalid_refresh_token")]
    public async Task RefreshAccessToken_RotatedToken_CannotBeReused()
    {
        LoginResponseDTO session = await SignUp();

        HttpResponseMessage first = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = session.RefreshToken });
        HttpResponseMessage reuse = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = session.RefreshToken });

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        await reuse.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_refresh_token");
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: the session is the refresh token's, whoever's access token comes with it")]
    public async Task RefreshAccessToken_IsForTheTokensUser()
    {
        LoginResponseDTO owner = await SignUp();
        LoginResponseDTO other = await SignUp();
        Client.SetBearerToken(other.AccessToken);

        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = owner.RefreshToken });

        (await response.Content.ReadResourceAsync<LoginResponseDTO>())!.User.Id.Should().Be(owner.User.Id);
    }

    [Theory(DisplayName = "RefreshAccessTokenCommand: a deleted or deactivated user's refresh token returns auth.invalid_refresh_token")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefreshAccessToken_UserGone_ReturnsInvalid(bool deleted)
    {
        LoginResponseDTO session = await SignUp();

        if (deleted)
        {
            Client.SetBearerToken(session.AccessToken);
            (await Client.DeleteAsync(Routes.Users.Item.Replace("{id}", session.User.Id))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }
        else
        {
            using IServiceScope scope = _factory.Services.CreateScope();
            ApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            ApplicationUserId userId = (string)session.User.Id;
            ApplicationUser user = await dbContext.GetQueryable<ApplicationUser>().SingleAsync(user => user.Id == userId);
            dbContext.Entry(user).Property(user => user.IsActive).CurrentValue = false;
            await ((DbContext)dbContext).SaveChangesAsync();
        }

        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = session.RefreshToken });

        await response.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_refresh_token");
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: reusing a rotated refresh token revokes the session, the latest token included")]
    public async Task RefreshAccessToken_ReusedToken_RevokesTheSession()
    {
        LoginResponseDTO session = await SignUp();

        LoginResponseDTO second = await Refresh(session.RefreshToken);
        LoginResponseDTO third = await Refresh(second.RefreshToken);

        // The first token again: someone else has a copy of it.
        HttpResponseMessage reused = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = session.RefreshToken });
        HttpResponseMessage latest = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = third.RefreshToken });

        await reused.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_refresh_token");
        await latest.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_refresh_token");
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: reusing a token in one session leaves the user's other sessions working")]
    public async Task RefreshAccessToken_ReusedToken_LeavesOtherSessions()
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(credentials.Email, credentials.Password);
        LoginResponseDTO phone = await Client.LoginWithDetailsAsync(credentials.Email, credentials.Password);
        LoginResponseDTO laptop = await Client.LoginWithDetailsAsync(credentials.Email, credentials.Password);

        await Refresh(phone.RefreshToken);
        (await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = phone.RefreshToken })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = laptop.RefreshToken })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "RefreshAccessTokenCommand: a token revoked by signing out is a 401 and revokes nothing else")]
    public async Task RefreshAccessToken_SignedOutToken_RevokesNothingElse()
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(credentials.Email, credentials.Password);
        LoginResponseDTO signedOut = await Client.LoginWithDetailsAsync(credentials.Email, credentials.Password);

        Client.SetBearerToken(signedOut.AccessToken);
        (await Client.PostAsync(Routes.Auth.Logout, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        Client.DefaultRequestHeaders.Authorization = null;

        LoginResponseDTO later = await Client.LoginWithDetailsAsync(credentials.Email, credentials.Password);

        await (await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = signedOut.RefreshToken }))
            .ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_refresh_token");
        (await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = later.RefreshToken })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private async Task<LoginResponseDTO> Refresh(string refreshToken)
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = refreshToken });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return (await response.Content.ReadResourceAsync<LoginResponseDTO>())!;
    }

    private async Task<LoginResponseDTO> SignUp()
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(credentials.Email, credentials.Password);

        return await Client.LoginWithDetailsAsync(credentials.Email, credentials.Password);
    }
}
