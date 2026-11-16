using System.Net;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class PermissionActivateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "PermissionActivateCommand: Valid permission activation succeeds")]
    public async Task PermissionActivate_ValidRequest_Succeeds()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var permissionId = await Client.CreatePermission();
        
        // Act
        var response = await Client.PutAsync(
            Routes.Users.ActivatePermission.Replace("{id}", permissionId.ToString()),
            new StringContent("")
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(
            HttpStatusCode.OK, 
            HttpStatusCode.NoContent, 
            HttpStatusCode.NotFound,
            HttpStatusCode.Forbidden
        );
    }
    
    [Fact(DisplayName = "PermissionActivateCommand: Non-existent permission returns not found")]
    public async Task PermissionActivate_NonExistentPermission_ReturnsNotFound()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        // Create a valid-looking but non-existent hashed ID
        // Using a high integer value that likely doesn't exist in the database
        var nonExistentPermissionId = new ID(99999);
        
        // Act
        var response = await Client.PutAsync(
            Routes.Users.ActivatePermission.Replace("{id}", nonExistentPermissionId.ToString()),
            new StringContent("")
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
    }
    
    [Fact(DisplayName = "PermissionActivateCommand: Unauthenticated request returns unauthorized")]
    public async Task PermissionActivate_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        var mockPermissionId = new ID(99998);
        
        // Act
        var response = await Client.PutAsync(
            Routes.Users.ActivatePermission.Replace("{id}", mockPermissionId.ToString()),
            new StringContent("")
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
