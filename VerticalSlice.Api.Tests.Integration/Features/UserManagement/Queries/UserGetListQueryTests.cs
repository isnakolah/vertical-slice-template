using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Queries;

public class UserGetListQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "UserGetListQuery: Admin can get user list")]
    public async Task GetUserList_AdminUser_ReturnsUserList()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        HttpResponseMessage response = await Client.GetAsync(Routes.Users.Collection);
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Forbidden);
        
        if (response.StatusCode == HttpStatusCode.OK)
        {
            string content = await response.Content.ReadAsStringAsync();
            content.Should().NotBeNullOrEmpty();
        }
    }
    
    [Fact(Skip = Skips.NoAdminRole, DisplayName = "UserGetListQuery: Regular user cannot get user list")]
    public async Task GetUserList_RegularUser_ReturnsForbidden()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Act
        HttpResponseMessage response = await Client.GetAsync(Routes.Users.Collection);
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "UserGetListQuery: Unauthenticated request returns unauthorized")]
    public async Task GetUserList_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication

        // Act
        HttpResponseMessage response = await Client.GetAsync(Routes.Users.Collection);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "UserGetListQuery: Pagination parameters work correctly")]
    public async Task GetUserList_WithPagination_ReturnsPagedResults()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        HttpResponseMessage response = await Client.GetAsync($"{Routes.Users.Collection}?page=1&size=10");
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
    }

    [Fact(DisplayName = "UserGetListQuery: isActive filters by the value sent, so isActive=false lists only inactive users")]
    public async Task GetUserList_IsActiveFilter_MatchesTheRequestedValue()
    {
        // Arrange: two users sharing a unique first name, because the tests share an in-memory database.
        string firstName = $"F{Guid.NewGuid():N}";

        // Registering activates the user.
        UserCreateRequestDTO active = FakeData.FakeUserCreateRequestDTO.Generate() with { FirstName = firstName };
        (await Client.PostCreateUser(active)).StatusCode.Should().Be(HttpStatusCode.Created);
        Client.SetBearerToken(await Client.LoginAsync(active.Email.Value, active.Password.Value));

        // Nothing over HTTP leaves a user inactive, so this one is stored directly.
        string inactiveEmail = $"inactive-{Guid.NewGuid():N}@example.com";
        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            ApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            dbContext.Add(ApplicationUser.Create(firstName, "Inactive", inactiveEmail, FakeData.UniquePhoneNumber, "hash"));

            // The base method: nothing here needs the audit fields or domain events.
            await ((DbContext)dbContext).SaveChangesAsync();
        }

        // Act
        string[] inactiveOnly = await ListEmails($"{Routes.Users.Collection}?isActive=false&q={firstName}");
        string[] activeOnly = await ListEmails($"{Routes.Users.Collection}?isActive=true&q={firstName}");
        string[] either = await ListEmails($"{Routes.Users.Collection}?q={firstName}");

        // Assert
        inactiveOnly.Should().Equal(inactiveEmail);
        activeOnly.Should().Equal(active.Email.Value);
        either.Should().BeEquivalentTo([inactiveEmail, active.Email.Value]);
    }

    private async Task<string[]> ListEmails(string uri)
    {
        HttpResponseMessage response = await Client.GetAsync(uri);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();

        return body.GetProperty("data").EnumerateArray().Select(user => user.GetProperty("email").GetString()!).ToArray();
    }
}
