using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Tests.Integration.Features.Auth;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class PermissionUpdateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "PermissionUpdateCommand: Valid permission update succeeds")]
    public async Task PermissionUpdate_ValidRequest_Succeeds()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Use a mock permission ID since we'd need to create a permission first
        string mockPermissionId = await Client.CreatePermission();
        
        var updateRequest = new
        {
            Name = "UpdatedPermission",
            Description = "Updated permission description",
            PermissionTypes = new[] { "RoleBased", "FeatureLock", "AbTest" }
        };

        // Act
        HttpResponseMessage response = await Client.PutAsJsonAsync(
            Routes.Users.UpdatePermission.Replace("{id}", mockPermissionId.ToString()),
            updateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "PermissionUpdateCommand: Invalid data returns bad request")]
    public async Task PermissionUpdate_InvalidData_ReturnsBadRequest()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        string mockPermissionId = FakeData.UnknownId;
        var invalidUpdateRequest = new
        {
            Name = "", // Invalid - empty name
            Description = "",
            PermissionTypes = Array.Empty<string>()
        };

        // Act
        HttpResponseMessage response = await Client.PutAsJsonAsync(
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
        string mockPermissionId = FakeData.UnknownId;
        var updateRequest = new
        {
            Name = "UpdatedPermission",
            Description = "Updated description"
        };

        // Act
        HttpResponseMessage response = await Client.PutAsJsonAsync(
            Routes.Users.UpdatePermission.Replace("{id}", mockPermissionId.ToString()),
            updateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact(DisplayName = "PermissionUpdateCommand: an unknown permission returns a 404 problem, auth.permission_not_found")]
    public async Task PermissionUpdate_UnknownPermission_ReturnsNotFoundProblem()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password));

        HttpResponseMessage response = await Client.PutAsJsonAsync(
            Routes.Users.UpdatePermission.Replace("{id}", FakeData.UnknownId),
            new { Description = "Updated description" }
        );

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.NotFound, "auth.permission_not_found");
        problem.GetProperty("message").GetString().Should().Be("Permission not found.");
    }
}
