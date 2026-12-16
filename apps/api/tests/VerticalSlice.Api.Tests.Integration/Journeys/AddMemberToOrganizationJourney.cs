// Written from apps/api/http/flows/add-a-member-to-an-organization.http.
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class AddMemberToOrganizationJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Add a member to an organization: Create the organization → Add the member → Sign in as them too early → Activate them → Open their profile → Sign in as them → Find them among the active members → Add them again")]
    public async Task AddMemberToOrganization_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        Client.SetBearerToken(userToken);

        // Step 1: Create the organization
        HttpResponseMessage createTheOrganizationResponse = await Client.PostAsync(Routes.Organizations.Collection, Json($$$$"""
        {
          "name": "Members Ltd",
          "slug": "members-{{{{Guid.NewGuid()}}}}",
          "addresses": [
            {
              "primary": true,
              "type": "Office",
              "street": "1 Main Street",
              "city": "Springfield",
              "state": "IL",
              "postalCode": "62701",
              "country": "US"
            }
          ]
        }
        """));
        createTheOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationViewModel? createTheOrganizationBody = await createTheOrganizationResponse.Content.ReadResourceAsync<OrganizationViewModel>();
        createTheOrganizationBody!.Name.Should().Be("Members Ltd");
        createTheOrganizationBody.Slug.Should().Contain("members-");
        string organizationId = createTheOrganizationBody.Id;
        string slug = createTheOrganizationBody.Slug;

        // Step 2: Add the member
        HttpResponseMessage addTheMemberResponse = await Client.PostAsync(Routes.Organizations.Members.Replace("{organizationId}", organizationId), Json($$$$"""
        {
          "organizationEmail": "linus@{{{{slug}}}}.example",
          "organizationPhone": "+2{{{{UniqueDigits()}}}}",
          "newUser": {
            "firstName": "Linus",
            "lastName": "Newcomer",
            "email": "linus@{{{{slug}}}}.example",
            "password": "Correct-Horse-7",
            "phoneNumber": "+3{{{{UniqueDigits()}}}}"
          }
        }
        """));
        addTheMemberResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationMemberViewModel? addTheMemberBody = await addTheMemberResponse.Content.ReadResourceAsync<OrganizationMemberViewModel>();
        addTheMemberBody!.FirstName.Should().Be("Linus");
        addTheMemberBody.LastName.Should().Be("Newcomer");
        addTheMemberBody.OrganizationId.Should().Be(organizationId);
        addTheMemberBody.OrganizationEmail.Should().Contain("linus@members-");
        addTheMemberBody.OrganizationPhone.Should().Contain("+2");
        addTheMemberBody.Status.Should().Be("Pending");
        string newcomerId = addTheMemberBody.UserId;
        string newcomerEmail = addTheMemberBody.OrganizationEmail;

        // Step 3: Sign in as them too early
        HttpResponseMessage signInTooEarlyResponse = await SignInSignedOutAsync(newcomerEmail);
        signInTooEarlyResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement signInTooEarlyBody = await signInTooEarlyResponse.Content.ReadFromJsonAsync<JsonElement>();
        signInTooEarlyBody.GetProperty("code").GetString().Should().Be("auth.account_inactive");

        // Step 4: Activate them
        HttpResponseMessage activateThemResponse = await Client.PostAsync(Routes.Users.Activate.Replace("{id}", newcomerId), null);
        activateThemResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? activateThemBody = await activateThemResponse.Content.ReadResourceAsync<UserViewModel>();
        activateThemBody!.Id.Should().Be(newcomerId);
        activateThemBody.Active.Should().BeTrue();

        // Step 5: Open their profile
        HttpResponseMessage openTheirProfileResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", newcomerId));
        openTheirProfileResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? openTheirProfileBody = await openTheirProfileResponse.Content.ReadResourceAsync<UserViewModel>();
        openTheirProfileBody!.Id.Should().Be(newcomerId);
        openTheirProfileBody.Email.Should().Be(newcomerEmail);
        openTheirProfileBody.Active.Should().BeTrue();

        // Step 6: Sign in as them
        HttpResponseMessage signInAsThemResponse = await SignInSignedOutAsync(newcomerEmail);
        signInAsThemResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement signInAsThemBody = await signInAsThemResponse.Content.ReadFromJsonAsync<JsonElement>();
        signInAsThemBody.GetProperty("tokenType").GetString().Should().Be("Bearer");
        signInAsThemBody.GetProperty("user").GetProperty("id").GetString().Should().Be(newcomerId);

        // Step 7: Find them among the active members
        HttpResponseMessage findThemResponse = await Client.GetAsync(Routes.Organizations.Members.Replace("{organizationId}", organizationId) + "?status=Active");
        findThemResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement findThemBody = await findThemResponse.Content.ReadFromJsonAsync<JsonElement>();
        findThemBody.GetProperty("data").GetArrayLength().Should().Be(2);
        findThemBody.GetProperty("data").EnumerateArray().Select(member => member.GetProperty("userId").GetString()).Should().Contain(newcomerId);

        // Step 8: Add them again
        HttpResponseMessage addThemAgainResponse = await Client.PostAsync(Routes.Organizations.Members.Replace("{organizationId}", organizationId), Json($$$$"""
        {
          "organizationEmail": "{{{{newcomerEmail}}}}",
          "organizationPhone": "+4{{{{UniqueDigits()}}}}",
          "newUser": {
            "firstName": "Linus",
            "lastName": "Newcomer",
            "email": "{{{{newcomerEmail}}}}",
            "password": "Correct-Horse-7",
            "phoneNumber": "+5{{{{UniqueDigits()}}}}"
          }
        }
        """));
        addThemAgainResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        JsonElement addThemAgainBody = await addThemAgainResponse.Content.ReadFromJsonAsync<JsonElement>();
        addThemAgainBody.GetProperty("code").GetString().Should().Be("organization.member_details_taken");
    }

    private async Task<HttpResponseMessage> SignInSignedOutAsync(string email)
    {
        AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: new { email, password = "Correct-Horse-7" }
        );

        Client.DefaultRequestHeaders.Authorization = signedIn;
        return response;
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static string UniqueDigits() => $"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{Random.Shared.Next(1000)}";
}
