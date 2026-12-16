// Written from apps/api/http/flows/try-to-switch-a-feature-that-doesn-t-exist.http. Edit it and it stops following the flow. (73fbe204)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class TryToSwitchFeatureThatDoesnTExistJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Try to switch a feature that doesn't exist: See who you are → Create an organization → Switch it off for everyone → Switch it on for the organization → Switch it on for yourself → See that the organization has none")]
    public async Task TryToSwitchFeatureThatDoesnTExist_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await CreateSystemAdmin(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Step 1: See who you are
        HttpResponseMessage seeWhoYouAreResponse = await Client.GetAsync(Routes.Users.Current);
        seeWhoYouAreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeWhoYouAreBody = await seeWhoYouAreResponse.Content.ReadResourceAsync<UserViewModel>();
        seeWhoYouAreBody!.Active.Should().BeTrue();
        seeWhoYouAreBody.Id.Should().NotBeNullOrEmpty();
        string userId = seeWhoYouAreBody.Id;

        // Step 2: Create an organization
        using HttpRequestMessage createAnOrganizationRequest = new(HttpMethod.Post, Routes.Organizations.Collection);
        createAnOrganizationRequest.Content = new StringContent($$$$"""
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
          "name": "Switches Ltd",
          "slug": "switches-{{{{Guid.NewGuid()}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createAnOrganizationResponse = await Client.SendAsync(createAnOrganizationRequest);
        createAnOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationViewModel? createAnOrganizationBody = await createAnOrganizationResponse.Content.ReadResourceAsync<OrganizationViewModel>();
        createAnOrganizationBody!.Name.Should().Be("Switches Ltd");
        createAnOrganizationBody.Slug.Should().Contain("switches-");
        string organizationId = createAnOrganizationBody.Id;

        // Step 3: Switch it off for everyone
        using HttpRequestMessage switchItOffForEveryoneRequest = new(HttpMethod.Put, Routes.Features.KillSwitch.Replace("{featureId}", "unknown"));
        switchItOffForEveryoneRequest.Content = new StringContent("""
        {
          "active": true
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage switchItOffForEveryoneResponse = await Client.SendAsync(switchItOffForEveryoneRequest);
        switchItOffForEveryoneResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement switchItOffForEveryoneBody = await switchItOffForEveryoneResponse.Content.ReadFromJsonAsync<JsonElement>();
        switchItOffForEveryoneBody.GetProperty("code").GetString().Should().Be("request.malformed");
        (switchItOffForEveryoneBody.GetProperty("errors").GetProperty("featureId").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 4: Switch it on for the organization
        using HttpRequestMessage switchItOnForTheOrganizationRequest = new(HttpMethod.Put, Routes.Features.OrganizationState.Replace("{featureId}", "unknown").Replace("{organizationId}", organizationId));
        switchItOnForTheOrganizationRequest.Content = new StringContent("""
        {
          "enabled": true
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage switchItOnForTheOrganizationResponse = await Client.SendAsync(switchItOnForTheOrganizationRequest);
        switchItOnForTheOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement switchItOnForTheOrganizationBody = await switchItOnForTheOrganizationResponse.Content.ReadFromJsonAsync<JsonElement>();
        switchItOnForTheOrganizationBody.GetProperty("code").GetString().Should().Be("request.malformed");
        (switchItOnForTheOrganizationBody.GetProperty("errors").GetProperty("featureId").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 5: Switch it on for yourself
        using HttpRequestMessage switchItOnForYourselfRequest = new(HttpMethod.Put, Routes.Features.UserState.Replace("{featureId}", "unknown").Replace("{userId}", userId));
        switchItOnForYourselfRequest.Content = new StringContent("""
        {
          "enabled": true
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage switchItOnForYourselfResponse = await Client.SendAsync(switchItOnForYourselfRequest);
        switchItOnForYourselfResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement switchItOnForYourselfBody = await switchItOnForYourselfResponse.Content.ReadFromJsonAsync<JsonElement>();
        switchItOnForYourselfBody.GetProperty("code").GetString().Should().Be("request.malformed");
        (switchItOnForYourselfBody.GetProperty("errors").GetProperty("featureId").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 6: See that the organization has none
        HttpResponseMessage seeThatTheOrganizationHasNoneResponse = await Client.GetAsync(Routes.Features.Organization.Replace("{organizationId}", organizationId));
        seeThatTheOrganizationHasNoneResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeThatTheOrganizationHasNoneBody = await seeThatTheOrganizationHasNoneResponse.Content.ReadFromJsonAsync<JsonElement>();
        (seeThatTheOrganizationHasNoneBody.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();
    }
}
