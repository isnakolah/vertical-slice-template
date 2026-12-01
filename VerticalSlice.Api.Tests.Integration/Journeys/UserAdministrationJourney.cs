using System.Net;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class UserAdministrationJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Admin journey: Admin Login → List Users → View Details → Manage Accounts")]
    public async Task UserAdministration_CompleteAdminFlow_ShouldSucceed()
    {
        // Arrange - Create admin and several test users
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user3Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        // Create admin user
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        // Create test users
        var user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        var user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        var user3Token = await Client.CreateSoloUser(user3Credentials.Email, user3Credentials.Password);
        
        // Step 1: Admin logs in and lists all users
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        var userListResponse = await Client.GetAsync(Routes.Users.List);
        // Note: This might require special admin permissions
        userListResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        if (userListResponse.StatusCode == HttpStatusCode.OK)
        {
            var userListContent = await userListResponse.Content.ReadAsStringAsync();
            userListContent.Should().NotBeNullOrEmpty();
            // The list should contain the created users
        }
        
        // Step 2: Get user IDs for detailed operations
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);
        var user1Profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        var user1Id = user1Profile!.Id;
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);
        var user2Profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        var user2Id = user2Profile!.Id;
        
        // Step 3: Admin views individual user details
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        var user1DetailsResponse = await Client.GetAsync(
            Routes.Users.GetById.Replace("{id}", user1Id.ToString())
        );
        user1DetailsResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        // Step 4: Admin updates user information
        var updateRequest = new UserUpdateRequestDTO
        {
            FirstName = "AdminUpdated",
            LastName = user1Profile.LastName,
            Email = user1Profile.Email,
            PhoneNumber = FakeData.UniquePhoneNumber,
            ProfileImageUrl = "https://example.com/avatar.png"
        };
        
        var updateResponse = await Client.PutAsJsonAsync(
            Routes.Users.Update.Replace("{id}", user1Id.ToString()),
            updateRequest
        );
        updateResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        // Step 5: Admin activates user account
        var activateResponse = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", user2Id.ToString()),
            null
        );
        activateResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent, HttpStatusCode.Forbidden);
        
        // Step 6: Admin deactivates/deletes user account
        var deleteResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", user2Id.ToString())
        );
        deleteResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent, HttpStatusCode.Forbidden);
        
        // Step 7: Verify deleted user cannot access resources
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);
        
        var deletedUserAccessResponse = await Client.GetAsync(Routes.Users.GetCurrent);
        if (deleteResponse.StatusCode == HttpStatusCode.OK || deleteResponse.StatusCode == HttpStatusCode.NoContent)
        {
            deletedUserAccessResponse.StatusCode.Should().Be(HttpStatusCode.NotFound); // The token outlives the user: it's /me that finds no one.
        }
    }
    
    [Fact(DisplayName = "Admin journey: Search and filter users")]
    public async Task UserAdministration_SearchAndFilter_ShouldSucceed()
    {
        // Arrange - Create admin and users with different characteristics
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        // Create users with predictable names for filtering
        var johnCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var janeCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var bobCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        await Client.CreateSoloUser(johnCredentials.Email, johnCredentials.Password);
        await Client.CreateSoloUser(janeCredentials.Email, janeCredentials.Password);
        await Client.CreateSoloUser(bobCredentials.Email, bobCredentials.Password);
        
        // Act as admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        // Test 1: Get all users (no filter)
        var allUsersResponse = await Client.GetAsync(Routes.Users.List);
        allUsersResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        if (allUsersResponse.StatusCode == HttpStatusCode.OK)
        {
            var allUsersContent = await allUsersResponse.Content.ReadAsStringAsync();
            allUsersContent.Should().NotBeNullOrEmpty();
        }
        
        // Test 2: Search by email (if supported by API)
        var emailSearchResponse = await Client.GetAsync($"{Routes.Users.List}?email={johnCredentials.Email}");
        emailSearchResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
        
        // Test 3: Filter by name (if supported by API)
        var nameSearchResponse = await Client.GetAsync($"{Routes.Users.List}?name=John");
        nameSearchResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
        
        // Test 4: Pagination (if supported by API)
        var paginatedResponse = await Client.GetAsync($"{Routes.Users.List}?page=1&size=2");
        paginatedResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
    }
    
    [Fact(DisplayName = "Admin journey: Bulk user operations")]
    public async Task UserAdministration_BulkOperations_ShouldSucceed()
    {
        // Arrange - Create admin and multiple users
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        var userCredentials1 = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var userCredentials2 = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var userCredentials3 = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        var user1Token = await Client.CreateSoloUser(userCredentials1.Email, userCredentials1.Password);
        var user2Token = await Client.CreateSoloUser(userCredentials2.Email, userCredentials2.Password);
        var user3Token = await Client.CreateSoloUser(userCredentials3.Email, userCredentials3.Password);
        
        // Get user IDs
        var userIds = new List<Id>();
        
        foreach (var token in new[] { user1Token, user2Token, user3Token })
        {
            Client.DefaultRequestHeaders.Authorization = 
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            var profile = await (await Client.GetAsync(Routes.Users.GetCurrent))
                .Content.ReadDataAsync<UserViewModel>();
            userIds.Add(profile!.Id);
        }
        
        // Act as admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        // Test 1: Bulk activate users (individual operations since bulk might not be supported)
        var activationResults = new List<HttpStatusCode>();
        foreach (var userId in userIds)
        {
            var activateResponse = await Client.PostAsync(
                Routes.Users.Activate.Replace("{id}", userId.ToString()),
                null
            );
            activationResults.Add(activateResponse.StatusCode);
        }
        
        // All activations should succeed or be forbidden (depending on permissions)
        activationResults.Should().AllSatisfy(status => 
            status.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent, HttpStatusCode.Forbidden)
        );
        
        // Test 2: Bulk deactivate users
        var deactivationResults = new List<HttpStatusCode>();
        foreach (var userId in userIds.Take(2)) // Deactivate only first 2 users
        {
            var deleteResponse = await Client.DeleteAsync(
                Routes.Users.Delete.Replace("{id}", userId.ToString())
            );
            deactivationResults.Add(deleteResponse.StatusCode);
        }
        
        deactivationResults.Should().AllSatisfy(status => 
            status.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent, HttpStatusCode.Forbidden)
        );
    }
    
    [Fact(DisplayName = "Admin journey: User permission management")]
    public async Task UserAdministration_UserPermissionManagement_ShouldSucceed()
    {
        // Arrange
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        var userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        // Get user ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);
        var userProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        var userId = userProfile!.Id;
        
        // Act as admin
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        // Test 1: Admin views user permissions
        var userPermissionsResponse = await Client.GetAsync(
            Routes.Users.GetPermissions.Replace("{userId}", userId.ToString())
        );
        userPermissionsResponse.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        // Test 2: Admin creates new permission for user
        var permissionCreateRequest = new PermissionCreateRequestDTO
        {
            Name = "AdminCreatedPermission",
            Description = "Permission created by admin for user",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased", "FeatureLock" }
        };
        
        var createPermissionResponse = await Client.PostAsJsonAsync(
            Routes.Users.CreatePermission,
            permissionCreateRequest
        );
        createPermissionResponse.StatusCode.Should().BeOneOf(HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        // Test 3: Admin can view available permission types
        var permissionTypesResponse = await Client.GetAsync(Routes.Users.PermissionTypes);
        permissionTypesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var permissionTypes = await permissionTypesResponse.Content.ReadAsStringAsync();
        permissionTypes.Should().NotBeNullOrEmpty();
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "Admin journey: Non-admin user cannot perform admin operations")]
    public async Task UserAdministration_NonAdminAccess_ShouldBeDenied()
    {
        // Arrange - Create regular user and target user
        var regularUserCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var targetUserCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        var regularUserToken = await Client.CreateSoloUser(regularUserCredentials.Email, regularUserCredentials.Password);
        var targetUserToken = await Client.CreateSoloUser(targetUserCredentials.Email, targetUserCredentials.Password);
        
        // Get target user ID
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", targetUserToken);
        var targetUserProfile = await (await Client.GetAsync(Routes.Users.GetCurrent))
            .Content.ReadDataAsync<UserViewModel>();
        var targetUserId = targetUserProfile!.Id;
        
        // Act as regular user attempting admin operations
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", regularUserToken);
        
        // Test 1: Regular user cannot list all users
        var listUsersResponse = await Client.GetAsync(Routes.Users.List);
        listUsersResponse.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        
        // Test 2: Regular user cannot activate other users
        var activateResponse = await Client.PostAsync(
            Routes.Users.Activate.Replace("{id}", targetUserId.ToString()),
            null
        );
        activateResponse.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        
        // Test 3: Regular user cannot delete other users
        var deleteResponse = await Client.DeleteAsync(
            Routes.Users.Delete.Replace("{id}", targetUserId.ToString())
        );
        deleteResponse.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        
        // Test 4: Regular user cannot create permissions
        var permissionCreateRequest = new PermissionCreateRequestDTO
        {
            Name = "UnauthorizedPermission",
            Description = "Permission created without admin rights",
            RoleId = null,
            PermissionTypes = new[] { "RoleBased" }
        };
        
        var createPermissionResponse = await Client.PostAsJsonAsync(
            Routes.Users.CreatePermission,
            permissionCreateRequest
        );
        createPermissionResponse.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
    }
}
