using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.Auth;

/// <summary>POST /api/users/auth/logout: revokes every refresh token the signed-in user has.</summary>
public class LogoutCurrentUserCommandTests(
        CustomWebApplicationFactory factory
    ) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "LogoutCurrentUserCommand: signing out returns 200, and the refresh token no longer works")]
    public async Task Logout_RevokesRefreshTokens()
    {
        LoginResponseDTO session = await SignIn();

        HttpResponseMessage logout = await Client.PostAsync(Routes.Users.Logout, null);
        HttpResponseMessage refresh = await Client.PutAsJsonAsync(Routes.Users.RefreshAccessToken, new { RefreshToken = session.RefreshToken });

        logout.StatusCode.Should().Be(HttpStatusCode.OK);
        await refresh.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.refresh_token_invalid");
    }

    [Fact(DisplayName = "LogoutCurrentUserCommand: signing out with no active session returns a 400 problem, auth.no_active_session")]
    public async Task Logout_Twice_ReturnsNoActiveSession()
    {
        await SignIn();
        (await Client.PostAsync(Routes.Users.Logout, null)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage response = await Client.PostAsync(Routes.Users.Logout, null);

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.no_active_session");
        problem.GetProperty("message").GetString().Should().Be("No active session found for the current user.");
    }

    [Fact(DisplayName = "LogoutCurrentUserCommand: an unauthenticated request returns 401")]
    public async Task Logout_Unauthenticated_ReturnsUnauthorized()
    {
        HttpResponseMessage response = await Client.PostAsync(Routes.Users.Logout, null);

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
