using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Queries;

public class UserGetByIdQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "UserGetByIdQuery: Valid user ID returns user profile")]
    public async Task GetUserById_ValidId_ReturnsUserProfile()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        // Get the user ID from current profile
        var currentUserResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        var currentUserPayload = await currentUserResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var currentUser = currentUserPayload!.Data;
        var userId = currentUser.Id;
        
        // Act
        var response = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", userId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var payload = await response.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        var userProfile = payload!.Data;
        userProfile.Should().NotBeNull();
        userProfile.Id.Should().Be(userId);
        userProfile.Email.Should().Be(userCredentials.Email);
        userProfile.PhoneNumber.Should().NotBeNullOrWhiteSpace();
    }
    
    [Fact(DisplayName = "UserGetByIdQuery: Non-existent user ID returns not found")]
    public async Task GetUserById_NonExistentId_ReturnsNotFound()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var nonExistentUserId = FakeData.UnknownId;
        
        // Act
        var response = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", nonExistentUserId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
    
    [Fact(DisplayName = "UserGetByIdQuery: Invalid GUID format returns bad request")]
    public async Task GetUserById_InvalidGuid_ReturnsBadRequest()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var invalidGuid = "invalid-guid-format";
        
        // Act
        var response = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", invalidGuid)
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
    
    [Fact(DisplayName = "UserGetByIdQuery: Unauthenticated request returns unauthorized")]
    public async Task GetUserById_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        var userId = FakeData.UnknownId;
        
        // Act
        var response = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", userId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
