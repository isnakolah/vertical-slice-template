using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Tests.Integration.Features.Auth;
using VerticalSlice.Api.Features.Auth.DTOs;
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
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        PermissionCreateRequestDTO permissionCreateRequest = new PermissionCreateRequestDTO
        {
            Name = $"TestPermission_{Guid.NewGuid():N}",
            Description = "Test permission for testing purposes",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased", "FeatureLock" }
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Permissions.Collection,
            permissionCreateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        response.Headers.Location!.OriginalString.Should().Be($"/api/v1/permissions/{body.GetProperty("id").GetString()}");
        body.GetProperty("name").GetString().Should().Be(permissionCreateRequest.Name);
    }
    
    [Fact(DisplayName = "PermissionCreateCommand: Invalid data returns bad request")]
    public async Task PermissionCreate_InvalidData_ReturnsBadRequest()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        PermissionCreateRequestDTO invalidPermissionRequest = new PermissionCreateRequestDTO
        {
            Name = "", // Invalid - empty name
            Description = "",
            RoleId = null,
            PermissionTypes = Array.Empty<string>() // Invalid - no permission types
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Permissions.Collection,
            invalidPermissionRequest
        );
        
        // Assert
        await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
    }
    
    [Fact(DisplayName = "PermissionCreateCommand: Unauthenticated request returns unauthorized")]
    public async Task PermissionCreate_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        PermissionCreateRequestDTO permissionCreateRequest = new PermissionCreateRequestDTO
        {
            Name = "TestPermission",
            Description = "Test permission",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased" }
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Permissions.Collection,
            permissionCreateRequest
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact(DisplayName = "PermissionCreateCommand: a name in use, in any case, returns a 409 problem naming the name")]
    public async Task PermissionCreate_NameTaken_ReturnsConflictProblem()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password));

        string name = $"TestPermission_{Guid.NewGuid():N}";
        PermissionCreateRequestDTO first = new PermissionCreateRequestDTO
        {
            Name = name,
            Description = "First",
            RoleId = null,
            PermissionTypes = ["RoleBased"]
        };

        (await Client.PostAsJsonAsync(Routes.Permissions.Collection, first)).StatusCode.Should().Be(HttpStatusCode.Created);

        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Permissions.Collection, first with { Name = $"  {name.ToUpperInvariant()} " });

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.Conflict, "auth.permission_name_taken");
        problem.GetProperty("errors").GetProperty("name")[0].GetString().Should().Be("A permission with this name already exists.");
    }

    [Fact(DisplayName = "PermissionCreateCommand: an unknown role returns a 400 problem, auth.role_not_found, naming roleId")]
    public async Task PermissionCreate_UnknownRole_ReturnsBadRequestProblem()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password));

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Permissions.Collection,
            new
            {
                Name = $"TestPermission_{Guid.NewGuid():N}",
                Description = "With a role that doesn't exist",
                RoleId = FakeData.UnknownId,
                PermissionTypes = new[] { "RoleBased" }
            });

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.role_not_found");
        problem.GetProperty("errors").GetProperty("roleId")[0].GetString().Should().Be("Role not found.");
    }
}
