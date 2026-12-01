using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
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
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Get the user ID from current profile
        HttpResponseMessage currentUserResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        ApiResponse<UserViewModel>? currentUserPayload = await currentUserResponse.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel currentUser = currentUserPayload!.Data;
        string userId = currentUser.Id;

        // Act
        HttpResponseMessage response = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", userId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        ApiResponse<UserViewModel>? payload = await response.Content.ReadFromJsonAsync<ApiResponse<UserViewModel>>(JsonSerializerOptions.Web);
        UserViewModel userProfile = payload!.Data;
        userProfile.Should().NotBeNull();
        userProfile.Id.Should().Be(userId);
        userProfile.Email.Should().Be(userCredentials.Email);
        userProfile.PhoneNumber.Should().NotBeNullOrWhiteSpace();
    }
    
    [Fact(DisplayName = "UserGetByIdQuery: Non-existent user ID returns not found")]
    public async Task GetUserById_NonExistentId_ReturnsNotFound()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        string nonExistentUserId = FakeData.UnknownId;

        // Act
        HttpResponseMessage response = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", nonExistentUserId.ToString())
        );
        
        // Assert
        await response.ShouldBeUserNotFound();
    }
    
    [Fact(DisplayName = "UserGetByIdQuery: Invalid GUID format returns bad request")]
    public async Task GetUserById_InvalidGuid_ReturnsBadRequest()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        string invalidGuid = "invalid-guid-format";

        // Act
        HttpResponseMessage response = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", invalidGuid)
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
    
    [Fact(DisplayName = "UserGetByIdQuery: Unauthenticated request returns unauthorized")]
    public async Task GetUserById_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        string userId = FakeData.UnknownId;

        // Act
        HttpResponseMessage response = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", userId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
