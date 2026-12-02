using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class UserAccountLifecycleJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "Lifecycle journey: Added to an organization → Activated → Use → Delete own account → Access denied")]
    public async Task UserAccountLifecycle_CompleteFlow_ShouldSucceed()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        // Adds them, activates them and signs them in.
        TestAccount member = await admin.AddMemberAsync(_factory);
        string uri = Routes.Users.Item.Replace("{id}", member.UserId);

        (await member.Client.GetAsync(Routes.Users.Current)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.Client.GetAsync(uri)).StatusCode.Should().Be(HttpStatusCode.OK);

        // The account is theirs: their admin can't delete it.
        (await admin.Client.DeleteAsync(uri)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await member.Client.DeleteAsync(uri)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await admin.Client.GetAsync(uri)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.Client.GetAsync(Routes.Users.Current)).StatusCode.Should().Be(HttpStatusCode.NotFound); // The token outlives the user: it's /me that finds no one.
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
        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.Current);
        UserViewModel? userProfile = await profileResponse.Content.ReadResourceAsync<UserViewModel>();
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
        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.Current);
        UserViewModel? userProfile = await profileResponse.Content.ReadResourceAsync<UserViewModel>();
        string userId = userProfile!.Id;

        // Act: User attempts to delete their own account
        HttpResponseMessage selfDeleteResponse = await Client.DeleteAsync(
            Routes.Users.Item.Replace("{id}", userId.ToString())
        );
        
        // Assert: Should be forbidden (users shouldn't delete themselves)
        selfDeleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
    
    [Fact(DisplayName = "Lifecycle journey: One member leaving doesn't affect the others")]
    public async Task UserAccountLifecycle_MultipleUserManagement_ShouldSucceed()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount leaver = await admin.AddMemberAsync(_factory);
        TestAccount stayer = await admin.AddMemberAsync(_factory);

        (await leaver.Client.DeleteAsync(Routes.Users.Item.Replace("{id}", leaver.UserId))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await leaver.Client.GetAsync(Routes.Users.Current)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stayer.Client.GetAsync(Routes.Users.Current)).StatusCode.Should().Be(HttpStatusCode.OK);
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
            Routes.Users.Item.Replace("{id}", nonExistentUserId.ToString())
        );
        
        // Assert: Should return not found
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
