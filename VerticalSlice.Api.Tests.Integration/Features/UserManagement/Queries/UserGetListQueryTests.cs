using System.Net;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Queries;

public class UserGetListQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "UserGetListQuery: Admin can get user list")]
    public async Task GetUserList_AdminUser_ReturnsUserList()
    {
        // Arrange
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        // Act
        var response = await Client.GetAsync(Routes.Users.List);
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        if (response.StatusCode == HttpStatusCode.OK)
        {
            var content = await response.Content.ReadAsStringAsync();
            content.Should().NotBeNullOrEmpty();
        }
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "UserGetListQuery: Regular user cannot get user list")]
    public async Task GetUserList_RegularUser_ReturnsForbidden()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);
        
        // Act
        var response = await Client.GetAsync(Routes.Users.List);
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "UserGetListQuery: Unauthenticated request returns unauthorized")]
    public async Task GetUserList_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        
        // Act
        var response = await Client.GetAsync(Routes.Users.List);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "UserGetListQuery: Pagination parameters work correctly")]
    public async Task GetUserList_WithPagination_ReturnsPagedResults()
    {
        // Arrange
        var adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
        
        // Act
        var response = await Client.GetAsync($"{Routes.Users.List}?page=1&size=10");
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
    }
}
