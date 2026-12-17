// Written from apps/api/http/flows/see-which-features-are-on.http. Edit it and it stops following the flow. (3f9c8a46)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class SeeWhichFeaturesAreOnJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "See which features are on: See who you are → See your own features → See them by your ID → See your organization's features → Create another organization → See that one's features → See your features signed out")]
    public async Task SeeWhichFeaturesAreOn_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        // Create user and login
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        string loginToken = await Client.LoginAsync(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", loginToken);

        // Step 1: See who you are
        HttpResponseMessage seeWhoYouAreResponse = await Client.GetAsync(Routes.Users.Current);
        seeWhoYouAreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeWhoYouAreBody = await seeWhoYouAreResponse.Content.ReadResourceAsync<UserViewModel>();
        seeWhoYouAreBody!.Role.Should().Be("SoloUser");
        string userId = seeWhoYouAreBody.Id;

        // Step 2: See your own features
        HttpResponseMessage seeYourOwnFeaturesResponse = await Client.GetAsync(Routes.Features.CurrentUser);
        seeYourOwnFeaturesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeYourOwnFeaturesBody = await seeYourOwnFeaturesResponse.Content.ReadFromJsonAsync<JsonElement>();
        (seeYourOwnFeaturesBody.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 3: See them by your ID
        HttpResponseMessage seeThemByYourIDResponse = await Client.GetAsync(Routes.Features.User.Replace("{userId}", userId));
        seeThemByYourIDResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeThemByYourIDBody = await seeThemByYourIDResponse.Content.ReadFromJsonAsync<JsonElement>();
        (seeThemByYourIDBody.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 4: See your organization's features
        HttpResponseMessage seeYourOrganizationSFeaturesResponse = await Client.GetAsync(Routes.Features.CurrentOrganization);
        seeYourOrganizationSFeaturesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeYourOrganizationSFeaturesBody = await seeYourOrganizationSFeaturesResponse.Content.ReadFromJsonAsync<JsonElement>();
        (seeYourOrganizationSFeaturesBody.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 5: Create another organization
        using HttpRequestMessage createAnotherOrganizationRequest = new(HttpMethod.Post, Routes.Organizations.Collection);
        createAnotherOrganizationRequest.Content = new StringContent($$$$"""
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
          "name": "Features Ltd",
          "slug": "features-{{{{Guid.NewGuid()}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createAnotherOrganizationResponse = await Client.SendAsync(createAnotherOrganizationRequest);
        createAnotherOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationViewModel? createAnotherOrganizationBody = await createAnotherOrganizationResponse.Content.ReadResourceAsync<OrganizationViewModel>();
        createAnotherOrganizationBody!.Name.Should().Be("Features Ltd");
        createAnotherOrganizationBody.Slug.Should().Contain("features-");
        string organizationId = createAnotherOrganizationBody.Id;

        // Step 6: See that one's features
        HttpResponseMessage seeThatOneSFeaturesResponse = await Client.GetAsync(Routes.Features.Organization.Replace("{organizationId}", organizationId));
        seeThatOneSFeaturesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeThatOneSFeaturesBody = await seeThatOneSFeaturesResponse.Content.ReadFromJsonAsync<JsonElement>();
        (seeThatOneSFeaturesBody.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 7: See your features signed out
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage seeYourFeaturesSignedOutResponse = await Client.GetAsync(Routes.Features.CurrentUser);
        Client.DefaultRequestHeaders.Authorization = signedIn;
        seeYourFeaturesSignedOutResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement seeYourFeaturesSignedOutBody = await seeYourFeaturesSignedOutResponse.Content.ReadFromJsonAsync<JsonElement>();
        seeYourFeaturesSignedOutBody.GetProperty("code").GetString().Should().Be("request.unauthenticated");
    }
}
