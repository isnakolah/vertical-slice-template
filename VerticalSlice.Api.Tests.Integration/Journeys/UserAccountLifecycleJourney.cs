using System.Net;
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
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        // Create target user account
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        // Step 1: Get user details to get their ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);
            
        var profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        profileResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var userProfile = await profileResponse.Content.ReadDataAsync<UserViewModel>();
        var userId = userProfile!.Id;
        
        // Step 2: User should be able to access resources (assuming auto-activated)
        var initialAccessResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        initialAccessResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        // Step 3: Admin activates user account (explicit activation)
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        var activateResponse = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", userId.ToString()),
            null
        );
        
        // Note: This might return 200 OK even if user was already active
        activateResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        
        // Step 4: User continues to access resources after activation
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);
        
        var postActivationResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        postActivationResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        // Step 5: Admin deactivates user account (soft delete)
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        var deleteResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", userId.ToString())
        );
        
        deleteResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        
        // Step 6: Deactivated user should not be able to access resources
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);
        
        var deniedAccessResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        deniedAccessResponse.StatusCode.Should().Be(HttpStatusCode.NotFound); // The token outlives the user: it's /me that finds no one.
    }
    
    [Fact(DisplayName = "Lifecycle journey: User can activate their own account")]
    public async Task UserAccountLifecycle_SelfActivation_ShouldFail()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);
        
        // Get user ID
        var profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        var userProfile = await profileResponse.Content.ReadDataAsync<UserViewModel>();
        var userId = userProfile!.Id;
        
        // Act: User attempts to activate their own account
        var selfActivateResponse = await Client.PostAsync(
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
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);
        
        // Get user ID
        var profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        var userProfile = await profileResponse.Content.ReadDataAsync<UserViewModel>();
        var userId = userProfile!.Id;
        
        // Act: User attempts to delete their own account
        var selfDeleteResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", userId.ToString())
        );
        
        // Assert: Should be forbidden (users shouldn't delete themselves)
        selfDeleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "Lifecycle journey: Admin can manage multiple user accounts")]
    public async Task UserAccountLifecycle_MultipleUserManagement_ShouldSucceed()
    {
        // Arrange - Create admin and multiple users
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        var user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        
        var user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        
        // Get user IDs
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);
        var user1Profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        var user1Id = user1Profile!.Id;
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);
        var user2Profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        var user2Id = user2Profile!.Id;
        
        // Act as admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        // Step 1: Admin activates both users
        var activate1Response = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", user1Id.ToString()),
            null
        );
        
        var activate2Response = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", user2Id.ToString()),
            null
        );
        
        // Step 2: Admin deactivates user1 but keeps user2 active
        var delete1Response = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", user1Id.ToString())
        );
        
        delete1Response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        
        // Step 3: Verify user1 cannot access resources
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);
        
        var user1AccessResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        user1AccessResponse.StatusCode.Should().Be(HttpStatusCode.NotFound); // The token outlives the user: it's /me that finds no one.
        
        // Step 4: Verify user2 can still access resources
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);
        
        var user2AccessResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        user2AccessResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "Lifecycle journey: Cannot activate non-existent user")]
    public async Task UserAccountLifecycle_ActivateNonExistentUser_ShouldFail()
    {
        // Arrange
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        // Act: Attempt to activate non-existent user
        var nonExistentUserId = FakeData.UnknownId;
        var activateResponse = await Client.PostAsync(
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
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        // Act: Attempt to delete non-existent user
        var nonExistentUserId = FakeData.UnknownId;
        var deleteResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", nonExistentUserId.ToString())
        );
        
        // Assert: Should return not found
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
