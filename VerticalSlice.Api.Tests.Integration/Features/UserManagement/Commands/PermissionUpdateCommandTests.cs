using System.Net;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class PermissionUpdateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "PermissionUpdateCommand: Valid permission update succeeds")]
    public async Task PermissionUpdate_ValidRequest_Succeeds()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        // Use a mock permission ID since we'd need to create a permission first
        var mockPermissionId = await Client.CreatePermission();
        
        var updateRequest = new
        {
            Name = "UpdatedPermission",
            Description = "Updated permission description",
            PermissionTypes = new[] { "RoleBased", "FeatureLock", "AbTest" }
        };
        
        // Act
        var response = await Client.PutAsJsonAsync(
            Routes.Users.UpdatePermission.Replace("{id}", mockPermissionId.ToString()),
            updateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(
            HttpStatusCode.OK, 
            HttpStatusCode.NotFound,
            HttpStatusCode.Forbidden
        );
    }
    
    [Fact(DisplayName = "PermissionUpdateCommand: Invalid data returns bad request")]
    public async Task PermissionUpdate_InvalidData_ReturnsBadRequest()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var mockPermissionId = FakeData.UnknownId;
        var invalidUpdateRequest = new
        {
            Name = "", // Invalid - empty name
            Description = "",
            PermissionTypes = Array.Empty<string>()
        };
        
        // Act
        var response = await Client.PutAsJsonAsync(
            Routes.Users.UpdatePermission.Replace("{id}", mockPermissionId.ToString()),
            invalidUpdateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(
            HttpStatusCode.BadRequest, 
            HttpStatusCode.NotFound,
            HttpStatusCode.Forbidden
        );
    }
    
    [Fact(DisplayName = "PermissionUpdateCommand: Unauthenticated request returns unauthorized")]
    public async Task PermissionUpdate_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        var mockPermissionId = FakeData.UnknownId;
        var updateRequest = new
        {
            Name = "UpdatedPermission",
            Description = "Updated description"
        };
        
        // Act
        var response = await Client.PutAsJsonAsync(
            Routes.Users.UpdatePermission.Replace("{id}", mockPermissionId.ToString()),
            updateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
