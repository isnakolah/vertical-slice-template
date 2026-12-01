using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Queries;

public class UserGetCurrentQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "UserGetCurrentQuery: Authenticated user gets own profile")]
    public async Task GetCurrentUser_AuthenticatedUser_ReturnsProfile()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Act
        HttpResponseMessage response = await Client.GetAsync(Routes.Users.GetCurrent);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        ApiResponse<UserViewModel>? payload = await response.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel userProfile = payload!.Data;
        userProfile.Should().NotBeNull();
        userProfile.Email.Should().Be(userCredentials.Email);
        userProfile.PhoneNumber.Should().NotBeNullOrWhiteSpace();
        userProfile.Id.Should().NotBeEmpty();
    }
    
    [Fact(DisplayName = "UserGetCurrentQuery: Unauthenticated request returns unauthorized")]
    public async Task GetCurrentUser_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication header

        // Act
        HttpResponseMessage response = await Client.GetAsync(Routes.Users.GetCurrent);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "UserGetCurrentQuery: Invalid token returns unauthorized")]
    public async Task GetCurrentUser_InvalidToken_ReturnsUnauthorized()
    {
        // Arrange
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "invalid-token");

        // Act
        HttpResponseMessage response = await Client.GetAsync(Routes.Users.GetCurrent);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact(DisplayName = "UserGetCurrentQuery: A signed-in user deleted since signing in gets a 404 problem with user.not_found")]
    public async Task GetCurrentUser_DeletedSinceSigningIn_ReturnsNotFoundProblem()
    {
        // Arrange: the token stays valid after the account is deleted.
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password));

        UserViewModel? me = await (await Client.GetAsync(Routes.Users.GetCurrent)).Content.ReadDataAsync<UserViewModel>();
        (await Client.DeleteAsync(Routes.Users.Delete.Replace("{id}", me!.Id))).StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        HttpResponseMessage response = await Client.GetAsync(Routes.Users.GetCurrent);

        // Assert
        await response.ShouldBeUserNotFound();
    }
}
