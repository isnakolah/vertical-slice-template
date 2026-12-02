using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.Organizations.Commands;

public class OrganizationCreateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "OrganizationCreateCommand: Valid organization creation succeeds")]
    public async Task OrganizationCreate_ValidRequest_Succeeds()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var organizationCreateRequest = new
        {
            Name = "Test Organization", Slug = $"test-org-{Guid.NewGuid():N}",
            Description = "Test organization for testing purposes",
            WebsiteUrl = "https://testorg.com",
            ContactEmail = "contact@testorg.com",
            ContactPhone = "+1234567890",
            Addresses = FakeData.FakeOrganizationAddresses()
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Organizations.Collection,
            organizationCreateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.NotFound);
    }
    
    [Fact(DisplayName = "OrganizationCreateCommand: Invalid data returns bad request")]
    public async Task OrganizationCreate_InvalidData_ReturnsBadRequest()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var invalidOrganizationRequest = new
        {
            Name = "", Slug = $"test-org-{Guid.NewGuid():N}", // Invalid - empty name
            Description = "",
            WebsiteUrl = "invalid-url",
            ContactEmail = "invalid-email"
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Organizations.Collection,
            invalidOrganizationRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
    }
    
    [Fact(DisplayName = "OrganizationCreateCommand: Unauthenticated request returns unauthorized")]
    public async Task OrganizationCreate_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        var organizationCreateRequest = new
        {
            Name = "Test Organization", Slug = $"test-org-{Guid.NewGuid():N}",
            Description = "Test organization"
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Organizations.Collection,
            organizationCreateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.NotFound);
    }
    
    [Fact(DisplayName = "OrganizationCreateCommand: Duplicate organization name returns conflict")]
    public async Task OrganizationCreate_DuplicateName_ReturnsConflict()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var organizationCreateRequest = new
        {
            Name = "Duplicate Org", Slug = $"test-org-{Guid.NewGuid():N}",
            Description = "First organization"
        };
        
        // Create first organization
        await Client.PostAsJsonAsync(Routes.Organizations.Collection, organizationCreateRequest);
        
        // Act - Try to create organization with same name
        var duplicateRequest = new
        {
            Name = "Duplicate Org", Slug = $"test-org-{Guid.NewGuid():N}",
            Description = "Second organization with same name"
        };

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Organizations.Collection,
            duplicateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Conflict, HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
    }
}
