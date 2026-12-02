using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.Auth;

/// <summary>POST /api/v1/auth/logout: revokes every refresh token the signed-in user has, and answers 204.</summary>
public class LogoutCurrentUserCommandTests(
        CustomWebApplicationFactory factory
    ) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "LogoutCurrentUserCommand: signing out returns 204, and the refresh token no longer works")]
    public async Task Logout_RevokesRefreshTokens()
    {
        LoginResponseDTO session = await SignIn();

        HttpResponseMessage logout = await Client.PostAsync(Routes.Auth.Logout, null);
        HttpResponseMessage refresh = await Client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = session.RefreshToken });

        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await refresh.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_refresh_token");
    }

    [Fact(DisplayName = "LogoutCurrentUserCommand: signing out again is idempotent, 204 with nothing left to revoke")]
    public async Task Logout_Twice_IsIdempotent()
    {
        await SignIn();
        (await Client.PostAsync(Routes.Auth.Logout, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        HttpResponseMessage response = await Client.PostAsync(Routes.Auth.Logout, null);

        // The goal state, signed out, already holds: a retried logout isn't an error.
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
    }

    [Fact(DisplayName = "LogoutCurrentUserCommand: an unauthenticated request returns 401")]
    public async Task Logout_Unauthenticated_ReturnsUnauthorized()
    {
        HttpResponseMessage response = await Client.PostAsync(Routes.Auth.Logout, null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<LoginResponseDTO> SignIn()
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(credentials.Email, credentials.Password);
        LoginResponseDTO session = await Client.LoginWithDetailsAsync(credentials.Email, credentials.Password);
        Client.SetBearerToken(session.AccessToken);

        return session;
    }
}
