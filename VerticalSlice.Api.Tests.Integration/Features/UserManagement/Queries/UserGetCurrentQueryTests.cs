using System.Net;
using System.Text.Json;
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
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        // Act
        var response = await Client.GetAsync(Routes.Users.GetCurrent);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var payload = await response.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var userProfile = payload!.Data;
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
        var response = await Client.GetAsync(Routes.Users.GetCurrent);
        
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
        var response = await Client.GetAsync(Routes.Users.GetCurrent);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
