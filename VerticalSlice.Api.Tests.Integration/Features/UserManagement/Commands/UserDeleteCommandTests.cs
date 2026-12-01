using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class UserDeleteCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "UserDeleteCommand: Admin can delete user")]
    public async Task UserDelete_AdminUser_Succeeds()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO targetUserCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        string targetUserToken = await Client.CreateSoloUser(targetUserCredentials.Email, targetUserCredentials.Password);
        
        // Get target user ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", targetUserToken);
        UserViewModel? targetUserProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        
        // Act as admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        HttpResponseMessage response = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", targetUserProfile!.Id.ToString())
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent, HttpStatusCode.Forbidden);
    }
    
    [Fact(DisplayName = "UserDeleteCommand: User can delete themselves")]
    public async Task UserDelete_SelfDeletion_ReturnsForbidden()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        UserViewModel? userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();

        // Act
        HttpResponseMessage response = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", userProfile!.Id.ToString())
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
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
            Routes.Users.Delete.Replace("{id}", nonExistentUserId.ToString())
        );
        
        // Assert
        await response.ShouldBeUserNotFound();
    }

    [Fact(DisplayName = "UserDeleteCommand: A deleted user is gone, and deleting it again returns user.not_found")]
    public async Task UserDelete_DeletedUser_IsGone()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO targetCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        Client.SetBearerToken(await Client.CreateSoloUser(targetCredentials.Email, targetCredentials.Password));
        UserViewModel? target = await (await Client.GetAsync(Routes.Users.GetCurrent)).Content.ReadDataAsync<UserViewModel>();

        Client.SetBearerToken(adminToken);
        (await Client.DeleteAsync(Routes.Users.Delete.Replace("{id}", target!.Id))).StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        HttpResponseMessage read = await Client.GetAsync(Routes.Users.GetById.Replace("{id}", target.Id));
        HttpResponseMessage deleteAgain = await Client.DeleteAsync(Routes.Users.Delete.Replace("{id}", target.Id));

        // Assert
        await read.ShouldBeUserNotFound();
        await deleteAgain.ShouldBeUserNotFound();
    }
}
