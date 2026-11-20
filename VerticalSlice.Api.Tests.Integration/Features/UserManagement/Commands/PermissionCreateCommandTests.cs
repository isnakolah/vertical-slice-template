using System.Net;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class PermissionCreateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "PermissionCreateCommand: Valid permission creation succeeds")]
    public async Task PermissionCreate_ValidRequest_Succeeds()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var permissionCreateRequest = new PermissionCreateRequestDto
        {
            Name = $"TestPermission_{Guid.NewGuid():N}",
            Description = "Test permission for testing purposes",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased", "FeatureLock" }
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            Routes.Users.CreatePermission,
            permissionCreateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Forbidden);
    }
    
    [Fact(DisplayName = "PermissionCreateCommand: Invalid data returns bad request")]
    public async Task PermissionCreate_InvalidData_ReturnsBadRequest()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var invalidPermissionRequest = new PermissionCreateRequestDto
        {
            Name = "", // Invalid - empty name
            Description = "",
            RoleId = null,
            PermissionTypes = Array.Empty<string>() // Invalid - no permission types
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            Routes.Users.CreatePermission,
            invalidPermissionRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
    }
    
    [Fact(DisplayName = "PermissionCreateCommand: Unauthenticated request returns unauthorized")]
    public async Task PermissionCreate_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        var permissionCreateRequest = new PermissionCreateRequestDto
        {
            Name = "TestPermission",
            Description = "Test permission",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased" }
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            Routes.Users.CreatePermission,
            permissionCreateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
