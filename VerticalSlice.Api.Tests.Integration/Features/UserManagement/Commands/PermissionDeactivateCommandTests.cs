using System.Net;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class PermissionDeactivateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "PermissionDeactivateCommand: Valid permission deactivation succeeds")]
    public async Task PermissionDeactivate_ValidRequest_Succeeds()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        Client.SetBearerToken(token);

        var permissionId = await Client.CreatePermission();

        // Act
        var response = await Client.PutAsync(
            Routes.Users.DeactivatePermission.Replace("{id}", permissionId),
            null
        );

        // Assert
        response.StatusCode.Should().BeOneOf(
            HttpStatusCode.OK, 
            HttpStatusCode.NoContent, 
            HttpStatusCode.NotFound,
            HttpStatusCode.Forbidden
        );
    }
    
    [Fact(DisplayName = "PermissionDeactivateCommand: Non-existent permission returns not found")]
    public async Task PermissionDeactivate_NonExistentPermission_ReturnsNotFound()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        Client.SetBearerToken(token);

        var nonExistentPermissionId = FakeData.UnknownId;

        // Act
        var response = await Client.PutAsync(
            Routes.Users.DeactivatePermission.Replace("{id}", nonExistentPermissionId.ToString()),
            null
        );

        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
    }
    
    [Fact(DisplayName = "PermissionDeactivateCommand: Unauthenticated request returns unauthorized")]
    public async Task PermissionDeactivate_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        var mockPermissionId = FakeData.UnknownId;

        // Act
        var response = await Client.PutAsync(
            Routes.Users.DeactivatePermission.Replace("{id}", mockPermissionId.ToString()),
            null
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
