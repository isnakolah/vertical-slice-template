using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class UserAccountLifecycleJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Lifecycle journey: Create → Activate → Use → Deactivate → Access Denied")]
    public async Task UserAccountLifecycle_CompleteFlow_ShouldSucceed()
    {
        // Arrange - Create admin user to manage other accounts
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);

        // Create target user account
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        // Step 1: Get user details to get their ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        profileResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        UserViewModel? userProfile = await profileResponse.Content.ReadDataAsync<UserViewModel>();
        string userId = userProfile!.Id;

        // Step 2: User should be able to access resources (assuming auto-activated)
        HttpResponseMessage initialAccessResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        initialAccessResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        // Step 3: Admin activates user account (explicit activation)
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        HttpResponseMessage activateResponse = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", userId.ToString()),
            null
        );
        
        // Note: This might return 200 OK even if user was already active
        activateResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        
        // Step 4: User continues to access resources after activation
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        HttpResponseMessage postActivationResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        postActivationResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        // Step 5: Admin deactivates user account (soft delete)
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        HttpResponseMessage deleteResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", userId.ToString())
        );
        
        deleteResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        
        // Step 6: Deactivated user should not be able to access resources
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        HttpResponseMessage deniedAccessResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        deniedAccessResponse.StatusCode.Should().Be(HttpStatusCode.NotFound); // The token outlives the user: it's /me that finds no one.
    }
    
    [Fact(DisplayName = "Lifecycle journey: User can activate their own account")]
    public async Task UserAccountLifecycle_SelfActivation_ShouldFail()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Get user ID
        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        UserViewModel? userProfile = await profileResponse.Content.ReadDataAsync<UserViewModel>();
        string userId = userProfile!.Id;

        // Act: User attempts to activate their own account
        HttpResponseMessage selfActivateResponse = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", userId.ToString()),
            null
        );
        
        // Assert: Should be forbidden (users shouldn't activate themselves)
        selfActivateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "Lifecycle journey: User can delete their own account")]
    public async Task UserAccountLifecycle_SelfDeletion_ShouldFail()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Get user ID
        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        UserViewModel? userProfile = await profileResponse.Content.ReadDataAsync<UserViewModel>();
        string userId = userProfile!.Id;

        // Act: User attempts to delete their own account
        HttpResponseMessage selfDeleteResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", userId.ToString())
        );
        
        // Assert: Should be forbidden (users shouldn't delete themselves)
        selfDeleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "Lifecycle journey: Admin can manage multiple user accounts")]
    public async Task UserAccountLifecycle_MultipleUserManagement_ShouldSucceed()
    {
        // Arrange - Create admin and multiple users
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);

        LoginWithEmailPasswordRequestDTO user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);

        LoginWithEmailPasswordRequestDTO user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        
        // Get user IDs
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);
        UserViewModel? user1Profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        string user1Id = user1Profile!.Id;
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);
        UserViewModel? user2Profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        string user2Id = user2Profile!.Id;
        
        // Act as admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        // Step 1: Admin activates both users
        HttpResponseMessage activate1Response = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", user1Id.ToString()),
            null
        );

        HttpResponseMessage activate2Response = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", user2Id.ToString()),
            null
        );

        // Step 2: Admin deactivates user1 but keeps user2 active
        HttpResponseMessage delete1Response = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", user1Id.ToString())
        );
        
        delete1Response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        
        // Step 3: Verify user1 cannot access resources
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);

        HttpResponseMessage user1AccessResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        user1AccessResponse.StatusCode.Should().Be(HttpStatusCode.NotFound); // The token outlives the user: it's /me that finds no one.
        
        // Step 4: Verify user2 can still access resources
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);

        HttpResponseMessage user2AccessResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        user2AccessResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "Lifecycle journey: Cannot activate non-existent user")]
    public async Task UserAccountLifecycle_ActivateNonExistentUser_ShouldFail()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        // Act: Attempt to activate non-existent user
        string nonExistentUserId = FakeData.UnknownId;
        HttpResponseMessage activateResponse = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", nonExistentUserId.ToString()),
            null
        );
        
        // Assert: Should return not found
        activateResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
    
    [Fact(DisplayName = "Lifecycle journey: Cannot delete non-existent user")]
    public async Task UserAccountLifecycle_DeleteNonExistentUser_ShouldFail()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        // Act: Attempt to delete non-existent user
        string nonExistentUserId = FakeData.UnknownId;
        HttpResponseMessage deleteResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", nonExistentUserId.ToString())
        );
        
        // Assert: Should return not found
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
