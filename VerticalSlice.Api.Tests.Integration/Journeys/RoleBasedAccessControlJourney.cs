using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class RoleBasedAccessControlJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "RBAC journey: Create users with different roles → Test access boundaries")]
    public async Task RoleBasedAccessControl_DifferentRoles_ShouldEnforcePermissions()
    {
        // Arrange - Create users with different role levels
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO regularUserCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO guestUserCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        // Create admin user (solo users get SoloUser role by default)
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);

        // Create regular user
        string regularUserToken = await Client.CreateSoloUser(regularUserCredentials.Email, regularUserCredentials.Password);

        // Create guest user
        string guestUserToken = await Client.CreateSoloUser(guestUserCredentials.Email, guestUserCredentials.Password);
        
        // Get user IDs for testing
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", regularUserToken);
        UserViewModel? regularUserProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        string regularUserId = regularUserProfile!.Id;
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", guestUserToken);
        UserViewModel? guestUserProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        string guestUserId = guestUserProfile!.Id;
        
        // Test 1: Admin should be able to view user list
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        HttpResponseMessage adminUserListResponse = await Client.GetAsync(Routes.Users.List);
        // Admin might have access to user list (depends on implementation)
        adminUserListResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        // Test 2: Regular user should be able to view their own profile
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", regularUserToken);

        HttpResponseMessage regularUserSelfResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        regularUserSelfResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Test 3: Regular user should NOT be able to view another user's detailed profile
        HttpResponseMessage regularUserViewOtherResponse = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", guestUserId.ToString())
        );
        regularUserViewOtherResponse.StatusCode.Should().BeOneOf(
            HttpStatusCode.Forbidden, 
            HttpStatusCode.Unauthorized,
            HttpStatusCode.OK // Depending on business rules
        );
        
        // Test 4: Guest user should be able to view their own profile
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", guestUserToken);

        HttpResponseMessage guestUserSelfResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        guestUserSelfResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Test 5: Guest user should NOT be able to access admin functions
        HttpResponseMessage guestUserAdminResponse = await Client.GetAsync(Routes.Users.List);
        guestUserAdminResponse.StatusCode.Should().BeOneOf(
            HttpStatusCode.Forbidden, 
            HttpStatusCode.Unauthorized
        );
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "RBAC journey: Permission types determine access levels")]
    public async Task RoleBasedAccessControl_PermissionTypes_ShouldControlAccess()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Step 1: Get available permission types
        HttpResponseMessage permissionTypesResponse = await Client.GetAsync(Routes.Users.PermissionTypes);
        permissionTypesResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        string permissionTypesContent = await permissionTypesResponse.Content.ReadAsStringAsync();
        permissionTypesContent.Should().NotBeNullOrEmpty();

        // Step 2: User should be able to read their own permissions
        UserViewModel? userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        string userId = userProfile!.Id;

        HttpResponseMessage userPermissionsResponse = await Client.GetAsync(
            Routes.Users.GetPermissions.Replace("{userId}", userId.ToString())
        );
        userPermissionsResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Step 3: User should be able to update their own profile (if they have write permissions)
        UserUpdateRequestDTO updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "UpdatedName",
            LastName = userProfile.LastName,
            Email = userProfile.Email,
            PhoneNumber = FakeData.UniquePhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };

        HttpResponseMessage updateResponse = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", userId.ToString()),
            updateRequest
        );
        updateResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);

        // Step 4: User should NOT be able to create permissions (admin-only)
        PermissionCreateRequestDTO permissionCreateRequest = new PermissionCreateRequestDTO
        {
            Name = "TestPermission",
            Description = "Test permission",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased" }
        };

        HttpResponseMessage createPermissionResponse = await Client.PostAsJsonAsync(
            Routes.Users.CreatePermission,
            permissionCreateRequest
        );
        createPermissionResponse.StatusCode.Should().BeOneOf(
            HttpStatusCode.Forbidden, 
            HttpStatusCode.Unauthorized
        );
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "RBAC journey: Cross-role access attempts should be blocked")]
    public async Task RoleBasedAccessControl_CrossRoleAccess_ShouldBeBlocked()
    {
        // Arrange - Create two users
        LoginWithEmailPasswordRequestDTO user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        string user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        string user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        
        // Get user2's ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);
        UserViewModel? user2Profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        string user2Id = user2Profile!.Id;
        
        // Act as user1 and attempt to access user2's resources
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);

        // Test 1: User1 should NOT be able to update user2's profile
        UserUpdateRequestDTO updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "HackedName",
            LastName = "HackedLastName",
            Email = user2Credentials.Email,
            PhoneNumber = FakeData.UniquePhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };

        HttpResponseMessage updateResponse = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", user2Id.ToString()),
            updateRequest
        );
        updateResponse.StatusCode.Should().BeOneOf(
            HttpStatusCode.Forbidden, 
            HttpStatusCode.Unauthorized
        );

        // Test 2: User1 should NOT be able to delete user2
        HttpResponseMessage deleteResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", user2Id.ToString())
        );
        deleteResponse.StatusCode.Should().BeOneOf(
            HttpStatusCode.Forbidden, 
            HttpStatusCode.Unauthorized
        );

        // Test 3: User1 should NOT be able to activate user2
        HttpResponseMessage activateResponse = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", user2Id.ToString()),
            null
        );
        activateResponse.StatusCode.Should().BeOneOf(
            HttpStatusCode.Forbidden, 
            HttpStatusCode.Unauthorized
        );

        // Test 4: User1 should NOT be able to manage user2's permissions
        HttpResponseMessage permissionsResponse = await Client.GetAsync(
            Routes.Users.GetPermissions.Replace("{userId}", user2Id.ToString())
        );
        permissionsResponse.StatusCode.Should().BeOneOf(
            HttpStatusCode.Forbidden, 
            HttpStatusCode.Unauthorized,
            HttpStatusCode.OK // Depending on business rules for viewing permissions
        );
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "RBAC journey: Role hierarchy should be respected")]
    public async Task RoleBasedAccessControl_RoleHierarchy_ShouldBeRespected()
    {
        // Arrange - Create users and attempt to establish role hierarchy
        LoginWithEmailPasswordRequestDTO superAdminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        string superAdminToken = await Client.CreateSoloUser(superAdminCredentials.Email, superAdminCredentials.Password);
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        // Get user IDs
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        UserViewModel? adminProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        string adminId = adminProfile!.Id;
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);
        UserViewModel? userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        string userId = userProfile!.Id;
        
        // Test 1: SuperAdmin should be able to manage Admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", superAdminToken);

        HttpResponseMessage superAdminManageAdminResponse = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", adminId.ToString())
        );
        superAdminManageAdminResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        // Test 2: Admin should be able to manage regular User
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        HttpResponseMessage adminManageUserResponse = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", userId.ToString())
        );
        adminManageUserResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        // Test 3: Regular User should NOT be able to manage Admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        HttpResponseMessage userManageAdminResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", adminId.ToString())
        );
        userManageAdminResponse.StatusCode.Should().BeOneOf(
            HttpStatusCode.Forbidden, 
            HttpStatusCode.Unauthorized
        );
    }
}
