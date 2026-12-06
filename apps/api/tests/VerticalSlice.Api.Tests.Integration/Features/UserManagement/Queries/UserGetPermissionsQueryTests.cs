using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Queries;

public class UserGetPermissionsQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "UserGetPermissionsQuery: User can get own permissions")]
    public async Task GetUserPermissions_OwnPermissions_ReturnsPermissions()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Get user ID
        UserViewModel? userProfile = await (await Client.GetAsync(Routes.Users.Current))
            .Content.ReadResourceAsync<UserViewModel>();
        string userId = userProfile!.Id;

        // Act
        HttpResponseMessage response = await Client.GetAsync(
            Routes.Users.Permissions.Replace("{userId}", userId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        string permissions = await response.Content.ReadAsStringAsync();
        permissions.Should().NotBeNull();
    }

    
    [Fact(DisplayName = "UserGetPermissionsQuery: Non-existent user returns not found")]
    public async Task GetUserPermissions_NonExistentUser_ReturnsNotFound()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        string nonExistentUserId = FakeData.UnknownId;

        // Act
        HttpResponseMessage response = await Client.GetAsync(
            Routes.Users.Permissions.Replace("{userId}", nonExistentUserId.ToString())
        );
        
        // Assert
        await response.ShouldBeUserNotFound();
    }
}
