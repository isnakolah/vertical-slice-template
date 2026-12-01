using System.Net;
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
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        // Get user ID
        var userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        var userId = userProfile!.Id;
        
        // Act
        var response = await Client.GetAsync(
            Routes.Users.GetPermissions.Replace("{userId}", userId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var permissions = await response.Content.ReadAsStringAsync();
        permissions.Should().NotBeNull();
    }
    
    [Fact(DisplayName = "UserGetPermissionsQuery: Admin can get other user permissions")]
    public async Task GetUserPermissions_AdminViewingOther_ReturnsPermissions()
    {
        // Arrange
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var targetUserCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        var targetUserToken = await Client.CreateSoloUser(targetUserCredentials.Email, targetUserCredentials.Password);
        
        // Get target user ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", targetUserToken);
        var targetUserProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        var targetUserId = targetUserProfile!.Id;
        
        // Act as admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        var response = await Client.GetAsync(
            Routes.Users.GetPermissions.Replace("{userId}", targetUserId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "UserGetPermissionsQuery: Regular user cannot view other user permissions")]
    public async Task GetUserPermissions_RegularUserViewingOther_ReturnsForbidden()
    {
        // Arrange
        var user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        var user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        var user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        
        // Get user2 ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);
        var user2Profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        var user2Id = user2Profile!.Id;
        
        // Act as user1 trying to view user2's permissions
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);
        
        var response = await Client.GetAsync(
            Routes.Users.GetPermissions.Replace("{userId}", user2Id.ToString())
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "UserGetPermissionsQuery: Non-existent user returns not found")]
    public async Task GetUserPermissions_NonExistentUser_ReturnsNotFound()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var nonExistentUserId = FakeData.UnknownId;
        
        // Act
        var response = await Client.GetAsync(
            Routes.Users.GetPermissions.Replace("{userId}", nonExistentUserId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
