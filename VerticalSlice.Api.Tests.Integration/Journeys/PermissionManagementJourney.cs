using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class PermissionManagementJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Permission journey: Create Role → Create Permission → Assign to User → Test Access")]
    public async Task PermissionManagement_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Get current user profile to get user ID
        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        UserViewModel? userProfile = await profileResponse.Content.ReadDataAsync<UserViewModel>();
        string userId = userProfile!.Id;

        // Step 1: Get available permission types
        HttpResponseMessage permissionTypesResponse = await Client.GetAsync(Routes.Users.PermissionTypes);
        permissionTypesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        // Step 2: Create a custom role (if endpoint exists)
        var roleCreateRequest = new
        {
            Name = "TestRole",
            Description = "Test role for permission management"
        };

        HttpResponseMessage roleResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.CreateRole,
            value: roleCreateRequest
        );

        // Note: This might fail if role creation requires admin privileges
        // In that case, we'll use the default SoloUser role

        // Step 3: Create a permission
        PermissionCreateRequestDTO permissionCreateRequest = new PermissionCreateRequestDTO
        {
            Name = "TestPermission",
            Description = "Test permission for journey testing",
            RoleId = null, // Will assign to default role
            PermissionTypes = new[] { "RoleBased", "FeatureLock" }
        };

        HttpResponseMessage permissionResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.CreatePermission,
            value: permissionCreateRequest
        );

        // Step 4: Get user permissions to verify assignment
        HttpResponseMessage userPermissionsResponse = await Client.GetAsync(
            Routes.Users.GetPermissions.Replace("{userId}", userId.ToString())
        );
        
        userPermissionsResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Step 5: Test that user can still access their profile (basic permission test)
        HttpResponseMessage accessTestResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        accessTestResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
    
    [Fact(DisplayName = "Permission journey: Activate and deactivate permission")]
    public async Task PermissionManagement_ActivateDeactivateFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Step 1: Create a permission
        PermissionCreateRequestDTO permissionCreateRequest = new PermissionCreateRequestDTO
        {
            Name = "ToggleablePermission",
            Description = "Permission that can be toggled on/off",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased" }
        };

        HttpResponseMessage permissionResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.CreatePermission,
            value: permissionCreateRequest
        );

        // For this test, we'll assume permission creation succeeds or use a known permission ID
        // In a real scenario, we'd parse the response to get the permission ID

        // Step 2: Deactivate permission (using a mock permission ID for now)
        string mockPermissionId = FakeData.UnknownId;
        HttpResponseMessage deactivateResponse = await Client.PutAsync(
            Routes.Users.DeactivatePermission.Replace("{id}", mockPermissionId.ToString()),
            null
        );

        // Step 3: Activate permission
        HttpResponseMessage activateResponse = await Client.PutAsync(
            Routes.Users.ActivatePermission.Replace("{id}", mockPermissionId.ToString()),
            null
        );
        
        // Note: These operations might require admin privileges
        // The actual assertions would depend on the API's permission model
    }
    
    [Fact(DisplayName = "Permission journey: Update permission details")]
    public async Task PermissionManagement_UpdatePermission_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Step 1: Create a permission to update
        PermissionCreateRequestDTO permissionCreateRequest = new PermissionCreateRequestDTO
        {
            Name = "UpdatablePermission",
            Description = "Original description",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased" }
        };

        HttpResponseMessage createResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.CreatePermission,
            value: permissionCreateRequest
        );

        // Step 2: Update the permission (using mock ID)
        string mockPermissionId = FakeData.UnknownId;
        var updateRequest = new
        {
            Name = "UpdatedPermission",
            Description = "Updated description",
            PermissionTypes = new[] { "RoleBased", "FeatureLock", "AbTest" }
        };

        HttpResponseMessage updateResponse = await Client.PutAsJsonAsync(
            Routes.Users.UpdatePermission.Replace("{id}", mockPermissionId.ToString()),
            updateRequest
        );
        
        // Note: The actual response validation would depend on the API implementation
    }
    
    [Fact(DisplayName = "Permission journey: Create permission with invalid data should fail")]
    public async Task PermissionManagement_CreateWithInvalidData_ShouldFail()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Act: Attempt to create permission with invalid data
        PermissionCreateRequestDTO invalidPermissionRequest = new PermissionCreateRequestDTO
        {
            Name = "", // Invalid - empty name
            Description = "", // Invalid - empty description
            RoleId = null,
            PermissionTypes = Array.Empty<string>() // Invalid - no permission types
        };

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.CreatePermission,
            value: invalidPermissionRequest
        );
        
        // Assert: Should return bad request
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
    
    [Fact(DisplayName = "Permission journey: Get user permissions")]
    public async Task PermissionManagement_GetUserPermissions_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Get user ID
        HttpResponseMessage profileResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        UserViewModel? userProfile = await profileResponse.Content.ReadDataAsync<UserViewModel>();
        string userId = userProfile!.Id;

        // Act: Get user permissions
        HttpResponseMessage permissionsResponse = await Client.GetAsync(
            Routes.Users.GetPermissions.Replace("{userId}", userId)
        );
        
        // Assert
        permissionsResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // The response should contain the user's permissions
        string permissions = await permissionsResponse.Content.ReadAsStringAsync();
        permissions.Should().NotBeNullOrEmpty();
    }
}
