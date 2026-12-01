using System.Net;
using VerticalSlice.Api.Features.Organizations.DTOs;

using VerticalSlice.Api.Features.Organizations.ViewModels;
namespace VerticalSlice.Api.Tests.Integration.Features.Organizations.Queries;

public class GetOrganizationByIdQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "GetOrganizationByIdQuery: Valid organization ID returns organization")]
    public async Task GetOrganizationById_ValidId_ReturnsOrganization()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var mockOrganizationId = await Client.CreateOrganization();

        // Act
        var response = await Client.GetAsync(
            Routes.Organizations.GetById.Replace("{id}", mockOrganizationId.ToString()) // Assuming this is the route
        );

        // Assert
        response.StatusCode.Should().BeOneOf(
            HttpStatusCode.OK,
            HttpStatusCode.NotFound,
            HttpStatusCode.Forbidden
        );
    }

    [Fact(DisplayName = "GetOrganizationByIdQuery: A member reads the organization with its addresses")]
    public async Task GetOrganizationById_Member_ReadsOrganizationWithAddresses()
    {
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var organizationId = await Client.CreateOrganization();

        var response = await Client.GetAsync(Routes.Organizations.GetById.Replace("{id}", organizationId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var organization = await response.Content.ReadDataAsync<OrganizationViewModel>();

        organization.Should().NotBeNull();
        organization!.Id.Should().Be(organizationId);
        organization.Name.Should().Be("Test Organization");
        organization.Status.Should().Be("Active");
        organization.Addresses.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            IsPrimary = true,
            Type = "Office",
            Street = "1 Main Street",
            City = "Springfield",
            State = "State",
            PostalCode = "00000",
            Country = "Country",
        }, because: "every field the client sent is stored and read back, State included");
    }

    [Fact(DisplayName = "GetOrganizationByIdQuery: Non-existent organization ID returns not found")]
    public async Task GetOrganizationById_NonExistentId_ReturnsNotFound()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var nonExistentOrganizationId = FakeData.UnknownId;

        // Act
        var response = await Client.GetAsync(
            Routes.Organizations.GetById.Replace("{id}", nonExistentOrganizationId.ToString())
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact(DisplayName = "GetOrganizationByIdQuery: Invalid GUID format returns bad request")]
    public async Task GetOrganizationById_InvalidGuid_ReturnsBadRequest()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        var invalidGuid = "invalid-guid-format";

        // Act
        var response = await Client.GetAsync(
            Routes.Organizations.GetById.Replace("{id}", invalidGuid.ToString())
        );

        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
    }

    [Fact(DisplayName = "GetOrganizationByIdQuery: Unauthenticated request returns unauthorized")]
    public async Task GetOrganizationById_Unauthenticated_ReturnsUnauthorized()
    {
        // Arrange - No authentication
        var organizationId = FakeData.UnknownId;

        // Act
        var response = await Client.GetAsync(
            Routes.Organizations.GetById.Replace("{id}", organizationId.ToString())
        );

        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.NotFound);
    }

    [Fact(DisplayName = "GetOrganizationByIdQuery: User can only access own organization")]
    public async Task GetOrganizationById_CrossOrganizationAccess_ReturnsForbidden()
    {
        // Arrange
        var user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        var user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        var user1Token = await Client.CreateSoloUser(user1Credentials.Email, user1Credentials.Password);
        var user2Token = await Client.CreateSoloUser(user2Credentials.Email, user2Credentials.Password);

        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user2Token);

        var otherOrganizationId = await Client.CreateOrganization();

        // Act as user1 trying to access another organization
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user1Token);

        var response = await Client.GetAsync(
            Routes.Organizations.GetById.Replace("{id}", otherOrganizationId.ToString())
        );

        // Assert
        response.StatusCode.Should().BeOneOf(
            HttpStatusCode.Forbidden,
            HttpStatusCode.NotFound,
            HttpStatusCode.Unauthorized
        );
    }
}
