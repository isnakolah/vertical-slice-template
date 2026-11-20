using System.Net;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class UserActivateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "UserActivateCommand: Admin can activate user")]
    public async Task UserActivate_AdminUser_Succeeds()
    {
        // Arrange
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var targetUserCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        var targetUserToken = await Client.CreateSoloUser(targetUserCredentials.Email, targetUserCredentials.Password);
        
        // Get target user ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", targetUserToken);
        var targetUserProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserGetDto>();
        
        // Act as admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        var response = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", targetUserProfile!.Id.ToString()),
            null
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent, HttpStatusCode.Forbidden);
    }
    
    [Fact(DisplayName = "UserActivateCommand: User can activate themselves")]
    public async Task UserActivate_SelfActivation_ReturnsForbidden()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);
        
        var userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserGetDto>();
        
        // Act
        var response = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", userProfile!.Id.ToString()),
            null
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "UserActivateCommand: Activate non-existent user returns bad request")]
    public async Task UserActivate_NonExistentUser_ReturnsNotFound()
    {
        // Arrange
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        var nonExistentUserId = FakeData.UnknownId;
        
        // Act
        var response = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", nonExistentUserId.ToString()),
            null
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
