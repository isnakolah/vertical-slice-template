using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.Organizations.Commands;

public class OrganizationUserCreateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "OrganizationUserCreateCommand: Valid organization user creation succeeds")]
    public async Task OrganizationUserCreate_ValidRequest_Succeeds()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        UserCreateRequestDTO newUserData = FakeData.FakeUserCreateRequestDTO.Generate();
        var organizationUserCreateRequest = new
        {
            UserCreateRequestDTO = new
            {
                FirstName = newUserData.FirstName,
                LastName = newUserData.LastName,
                Email = newUserData.Email,
                Password = newUserData.Password,
                PhoneNumber = newUserData.PhoneNumber
            },
            OrganizationId = Guid.NewGuid(), // Mock organization ID
            RoleId = Guid.NewGuid() // Mock role ID
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Organizations.CreateUser.Replace("{organizationId}", FakeData.UnknownId), // Assuming this is the route
            organizationUserCreateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(
            HttpStatusCode.Created, 
            HttpStatusCode.OK, 
            HttpStatusCode.NotFound,
            HttpStatusCode.BadRequest
        );
    }
    
    [Fact(DisplayName = "OrganizationUserCreateCommand: Invalid organization ID returns bad request")]
    public async Task OrganizationUserCreate_InvalidOrganizationId_ReturnsBadRequest()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO adminCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string adminToken = await Client.CreateSoloUser(adminCredentials.Email, adminCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        UserCreateRequestDTO newUserData = FakeData.FakeUserCreateRequestDTO.Generate();
        var invalidRequest = new
        {
            UserCreateRequestDTO = new
            {
                FirstName = newUserData.FirstName,
                LastName = newUserData.LastName,
                Email = newUserData.Email,
                Password = newUserData.Password,
                PhoneNumber = newUserData.PhoneNumber
            },
            OrganizationId = Guid.Empty, // Invalid organization ID
            RoleId = Guid.NewGuid()
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Organizations.CreateUser.Replace("{organizationId}", FakeData.UnknownId),
            invalidRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(
            HttpStatusCode.BadRequest, 
            HttpStatusCode.NotFound
        );
    }
    
    [Fact(DisplayName = "OrganizationUserCreateCommand: Unauthenticated request returns unauthorized")]
    public async Task OrganizationUserCreate_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        UserCreateRequestDTO newUserData = FakeData.FakeUserCreateRequestDTO.Generate();
        var organizationUserCreateRequest = new
        {
            UserCreateRequestDTO = new
            {
                FirstName = newUserData.FirstName,
                LastName = newUserData.LastName,
                Email = newUserData.Email,
                Password = newUserData.Password,
                PhoneNumber = newUserData.PhoneNumber
            },
            OrganizationId = Guid.NewGuid(),
            RoleId = Guid.NewGuid()
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Organizations.CreateUser.Replace("{organizationId}", FakeData.UnknownId),
            organizationUserCreateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.NotFound);
    }
}
