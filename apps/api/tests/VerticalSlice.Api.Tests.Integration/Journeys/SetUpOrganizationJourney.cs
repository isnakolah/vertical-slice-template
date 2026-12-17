// Written from apps/api/http/flows/set-up-an-organization.http. Edit it and it stops following the flow. (c68e77c0)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class SetUpOrganizationJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Set up an organization: See who you are → Create the organization → Open it → Find yourself among its members → Create another with the same slug → Create one without a name → Open it signed out")]
    public async Task SetUpOrganization_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Step 1: See who you are
        HttpResponseMessage seeWhoYouAreResponse = await Client.GetAsync(Routes.Users.Current);
        seeWhoYouAreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeWhoYouAreBody = await seeWhoYouAreResponse.Content.ReadResourceAsync<UserViewModel>();
        seeWhoYouAreBody!.Role.Should().Be("SoloUser");
        seeWhoYouAreBody.Active.Should().BeTrue();
        string userId = seeWhoYouAreBody.Id;

        // Step 2: Create the organization
        using HttpRequestMessage createTheOrganizationRequest = new(HttpMethod.Post, Routes.Organizations.Collection);
        createTheOrganizationRequest.Content = new StringContent($$$$"""
        {
          "addresses": [
            {
              "city": "Springfield",
              "country": "US",
              "postalCode": "62701",
              "primary": true,
              "state": "IL",
              "street": "1 Main Street",
              "type": "Office"
            }
          ],
          "contactEmail": "garden-{{{{Guid.NewGuid()}}}}@example.com",
          "description": "We grow vegetables.",
          "name": "Garden Club",
          "slug": "garden-{{{{Guid.NewGuid()}}}}",
          "status": "Active"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createTheOrganizationResponse = await Client.SendAsync(createTheOrganizationRequest);
        createTheOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonElement createTheOrganizationBody = await createTheOrganizationResponse.Content.ReadFromJsonAsync<JsonElement>();
        createTheOrganizationBody.GetProperty("name").GetString().Should().Be("Garden Club");
        (createTheOrganizationBody.GetProperty("slug").ToString().Contains("garden-")).Should().BeTrue();
        createTheOrganizationBody.GetProperty("description").GetString().Should().Be("We grow vegetables.");
        createTheOrganizationBody.GetProperty("status").GetString().Should().Be("Active");
        (createTheOrganizationBody.GetProperty("contactEmail").ToString().Contains("garden-")).Should().BeTrue();
        string contactEmail = createTheOrganizationBody.GetProperty("contactEmail").ToString();
        string organizationId = createTheOrganizationBody.GetProperty("id").ToString();
        string slug = createTheOrganizationBody.GetProperty("slug").ToString();

        // Step 3: Open it
        HttpResponseMessage openItResponse = await Client.GetAsync(Routes.Organizations.Item.Replace("{id}", organizationId));
        openItResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement openItBody = await openItResponse.Content.ReadFromJsonAsync<JsonElement>();
        openItBody.GetProperty("id").ToString().Should().Be(organizationId);
        openItBody.GetProperty("slug").ToString().Should().Be(slug);
        openItBody.GetProperty("name").GetString().Should().Be("Garden Club");
        openItBody.GetProperty("contactEmail").ToString().Should().Be(contactEmail);
        openItBody.GetProperty("addresses")[0].GetProperty("street").GetString().Should().Be("1 Main Street");
        openItBody.GetProperty("addresses")[0].GetProperty("city").GetString().Should().Be("Springfield");

        // Step 4: Find yourself among its members
        HttpResponseMessage findYourselfAmongItsMembersResponse = await Client.GetAsync(Routes.Organizations.Members.Replace("{organizationId}", organizationId));
        findYourselfAmongItsMembersResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement findYourselfAmongItsMembersBody = await findYourselfAmongItsMembersResponse.Content.ReadFromJsonAsync<JsonElement>();
        findYourselfAmongItsMembersBody.GetProperty("data").GetArrayLength().Should().Be(1);
        findYourselfAmongItsMembersBody.GetProperty("data")[0].GetProperty("userId").ToString().Should().Be(userId);
        findYourselfAmongItsMembersBody.GetProperty("data")[0].GetProperty("status").GetString().Should().Be("Active");

        // Step 5: Create another with the same slug
        using HttpRequestMessage createAnotherWithTheSameSlugRequest = new(HttpMethod.Post, Routes.Organizations.Collection);
        createAnotherWithTheSameSlugRequest.Content = new StringContent($$$$"""
        {
          "addresses": [
            {
              "city": "Springfield",
              "country": "US",
              "postalCode": "62701",
              "primary": true,
              "state": "IL",
              "street": "2 Main Street",
              "type": "Office"
            }
          ],
          "name": "Garden Club Two",
          "slug": "{{{{slug}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createAnotherWithTheSameSlugResponse = await Client.SendAsync(createAnotherWithTheSameSlugRequest);
        createAnotherWithTheSameSlugResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        JsonElement createAnotherWithTheSameSlugBody = await createAnotherWithTheSameSlugResponse.Content.ReadFromJsonAsync<JsonElement>();
        createAnotherWithTheSameSlugBody.GetProperty("code").GetString().Should().Be("organization.details_taken");
        (createAnotherWithTheSameSlugBody.GetProperty("errors").GetProperty("slug").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 6: Create one without a name
        using HttpRequestMessage createOneWithoutANameRequest = new(HttpMethod.Post, Routes.Organizations.Collection);
        createOneWithoutANameRequest.Content = new StringContent($$$$"""
        {
          "addresses": [],
          "name": "",
          "slug": "nameless-{{{{Guid.NewGuid()}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createOneWithoutANameResponse = await Client.SendAsync(createOneWithoutANameRequest);
        createOneWithoutANameResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement createOneWithoutANameBody = await createOneWithoutANameResponse.Content.ReadFromJsonAsync<JsonElement>();
        createOneWithoutANameBody.GetProperty("code").GetString().Should().Be("request.invalid");
        (createOneWithoutANameBody.GetProperty("errors").GetProperty("name").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 7: Open it signed out
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage openItSignedOutResponse = await Client.GetAsync(Routes.Organizations.Item.Replace("{id}", organizationId));
        Client.DefaultRequestHeaders.Authorization = signedIn;
        openItSignedOutResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement openItSignedOutBody = await openItSignedOutResponse.Content.ReadFromJsonAsync<JsonElement>();
        openItSignedOutBody.GetProperty("code").GetString().Should().Be("request.unauthenticated");
    }
}
