using System.Net;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class SoloUserUpdateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "SoloUserUpdateCommand: Valid update request succeeds")]
    public async Task SoloUserUpdate_ValidRequest_Succeeds()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        
        var updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "UpdatedFirstName",
            LastName = "UpdatedLastName",
            Email = userCredentials.Email,
            PhoneNumber = FakeData.UniquePhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };
        
        // Act
        var response = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", userProfile!.Id.ToString()),
            updateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var updatedUser = await response.Content.ReadDataAsync<UserViewModel>();
        updatedUser.Should().NotBeNull();
        updatedUser!.FirstName.Should().Be("UpdatedFirstName");
        updatedUser.LastName.Should().Be("UpdatedLastName");
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "SoloUserUpdateCommand: Update another user returns forbidden")]
    public async Task SoloUserUpdate_AnotherUser_ReturnsForbidden()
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
        
        // Act as user1 trying to update user2
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);
        
        var updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "HackedName",
            LastName = "HackedLastName",
            Email = user2Credentials.Email,
            PhoneNumber = FakeData.UniquePhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };
        
        var response = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", user2Profile!.Id.ToString()),
            updateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "SoloUserUpdateCommand: Invalid data returns bad request")]
    public async Task SoloUserUpdate_InvalidData_ReturnsBadRequest()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        
        var invalidUpdateRequest = new UserUpdateRequestDTO
        {
            FirstName = "", // Invalid - empty
            LastName = "", // Invalid - empty
            Email = "invalid-email", // Invalid format
            PhoneNumber = FakeData.UniquePhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };
        
        // Act
        var response = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", userProfile!.Id.ToString()),
            invalidUpdateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
