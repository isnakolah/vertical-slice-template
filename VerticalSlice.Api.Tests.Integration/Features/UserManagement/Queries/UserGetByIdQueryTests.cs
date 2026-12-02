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
        HttpResponseMessage currentUserResponse = await Client.GetAsync(Routes.Users.Current);
        UserViewModel? currentUserPayload = await currentUserResponse.Content.ReadFromJsonAsync<UserViewModel>(JsonSerializerOptions.Web);
        UserViewModel currentUser = currentUserPayload!;
        string userId = currentUser.Id;

        // Act
        HttpResponseMessage response = await Client.GetAsync(
            Routes.Users.Item.Replace("{id}", userId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        UserViewModel? payload = await response.Content.ReadFromJsonAsync<UserViewModel>(JsonSerializerOptions.Web);
        UserViewModel userProfile = payload!;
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
            Routes.Users.Item.Replace("{id}", nonExistentUserId.ToString())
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
            Routes.Users.Item.Replace("{id}", invalidGuid)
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
            Routes.Users.Item.Replace("{id}", userId.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
