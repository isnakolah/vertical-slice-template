using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Tests.Integration.Features.Auth;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class PermissionDeactivateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "PermissionDeactivateCommand: Valid permission deactivation succeeds")]
    public async Task PermissionDeactivate_ValidRequest_Succeeds()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        Client.SetBearerToken(token);

        string permissionId = await Client.CreatePermission();

        // Act
        HttpResponseMessage response = await Client.PutAsync(
            Routes.Users.DeactivatePermission.Replace("{id}", permissionId),
            null
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "PermissionDeactivateCommand: Non-existent permission returns not found")]
    public async Task PermissionDeactivate_NonExistentPermission_ReturnsNotFound()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        Client.SetBearerToken(token);

        string nonExistentPermissionId = FakeData.UnknownId;

        // Act
        HttpResponseMessage response = await Client.PutAsync(
            Routes.Users.DeactivatePermission.Replace("{id}", nonExistentPermissionId.ToString()),
            null
        );

        // Assert
        await response.ShouldBeAuthProblemAsync(HttpStatusCode.NotFound, "auth.permission_not_found");
    }
    
    [Fact(DisplayName = "PermissionDeactivateCommand: Unauthenticated request returns unauthorized")]
    public async Task PermissionDeactivate_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        string mockPermissionId = FakeData.UnknownId;

        // Act
        HttpResponseMessage response = await Client.PutAsync(
            Routes.Users.DeactivatePermission.Replace("{id}", mockPermissionId.ToString()),
            null
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
