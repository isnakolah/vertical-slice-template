using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class UserDeleteCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    
    [Fact(DisplayName = "UserDeleteCommand: User can delete themselves")]
    public async Task UserDelete_SelfDeletion_ReturnsForbidden()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        UserViewModel? userProfile = await (await Client.GetAsync(Routes.Users.Current))
            .Content.ReadResourceAsync<UserViewModel>();

        // Act
        HttpResponseMessage response = await Client.DeleteAsync(
            Routes.Users.Item.Replace("{id}", userProfile!.Id.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
    
    [Fact(DisplayName = "UserDeleteCommand: Delete non-existent user returns not found")]
    public async Task UserDelete_NonExistentUser_ReturnsNotFound()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        string nonExistentUserId = FakeData.UnknownId;

        // Act
        HttpResponseMessage response = await Client.DeleteAsync(
            Routes.Users.Item.Replace("{id}", nonExistentUserId.ToString())
        );
        
        // Assert
        await response.ShouldBeUserNotFound();
    }

    [Fact(DisplayName = "UserDeleteCommand: A deleted user is gone, and deleting it again returns user.not_found")]
    public async Task UserDelete_DeletedUser_IsGone()
    {
        // Arrange: the admin sees everyone, so a 404 means the user is gone and not just hidden.
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount target = await TestAccount.SignUpAsync(_factory);
        string uri = Routes.Users.Item.Replace("{id}", target.UserId);

        (await target.Client.DeleteAsync(uri)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Act and assert
        await (await admin.Client.GetAsync(uri)).ShouldBeUserNotFound();
        await (await admin.Client.DeleteAsync(uri)).ShouldBeUserNotFound();
        await (await target.Client.DeleteAsync(uri)).ShouldBeUserNotFound();
    }
}
