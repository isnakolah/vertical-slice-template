using System.Net;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Queries;

public class PermissionTypesQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "PermissionTypesQuery: Authenticated user can get permission types")]
    public async Task GetPermissionTypes_AuthenticatedUser_ReturnsPermissionTypes()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        // Act
        var response = await Client.GetAsync(Routes.Users.PermissionTypes);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var permissionTypes = await response.Content.ReadAsStringAsync();
        permissionTypes.Should().NotBeNullOrEmpty();
    }
    
    [Fact(DisplayName = "PermissionTypesQuery: Unauthenticated request returns unauthorized")]
    public async Task GetPermissionTypes_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        
        // Act
        var response = await Client.GetAsync(Routes.Users.PermissionTypes);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "PermissionTypesQuery: Response contains expected permission types")]
    public async Task GetPermissionTypes_ValidRequest_ContainsExpectedTypes()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        // Act
        var response = await Client.GetAsync(Routes.Users.PermissionTypes);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        
        var permissionTypes = await response.Content.ReadAsStringAsync();
        permissionTypes.Should().NotBeNullOrEmpty();
        
        // Verify response contains common permission types
        permissionTypes.Should().ContainAll("RoleBased", "FeatureLock", "ABTest", "Paywall");
    }
}
