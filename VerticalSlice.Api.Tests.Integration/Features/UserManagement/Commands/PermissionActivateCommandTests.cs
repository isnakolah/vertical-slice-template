using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Tests.Integration.Features.Auth;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class PermissionActivateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "PermissionActivateCommand: Valid permission activation succeeds")]
    public async Task PermissionActivate_ValidRequest_Succeeds()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        string permissionId = await Client.CreatePermission();

        // Act
        HttpResponseMessage response = await Client.PutAsync(
            Routes.Users.ActivatePermission.Replace("{id}", permissionId.ToString()),
            new StringContent("")
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "PermissionActivateCommand: Non-existent permission returns not found")]
    public async Task PermissionActivate_NonExistentPermission_ReturnsNotFound()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Create a valid-looking but non-existent hashed ID
        // Using a high integer value that likely doesn't exist in the database
        Id nonExistentPermissionId = new Id(99999);

        // Act
        HttpResponseMessage response = await Client.PutAsync(
            Routes.Users.ActivatePermission.Replace("{id}", nonExistentPermissionId.ToString()),
            new StringContent("")
        );
        
        // Assert
        await response.ShouldBeAuthProblemAsync(HttpStatusCode.NotFound, "auth.permission_not_found");
    }
    
    [Fact(DisplayName = "PermissionActivateCommand: Unauthenticated request returns unauthorized")]
    public async Task PermissionActivate_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        Id mockPermissionId = new Id(99998);

        // Act
        HttpResponseMessage response = await Client.PutAsync(
            Routes.Users.ActivatePermission.Replace("{id}", mockPermissionId.ToString()),
            new StringContent("")
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
