// Written from apps/api/http/flows/remove-a-member-from-an-organization.http. Edit it and it stops following the flow. (633c1327)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Organizations.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class RemoveMemberFromOrganizationJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Remove a member from an organization: Create the organization → Add the member → Remove them → See that they're gone → Remove them again → Remove yourself, the last admin → See that you're still a member")]
    public async Task RemoveMemberFromOrganization_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        // Create user and login
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        string loginToken = await Client.LoginAsync(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", loginToken);

        // Step 1: Create the organization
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
          "name": "Leavers Ltd",
          "slug": "leavers-{{{{Guid.NewGuid()}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createTheOrganizationResponse = await Client.SendAsync(createTheOrganizationRequest);
        createTheOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationViewModel? createTheOrganizationBody = await createTheOrganizationResponse.Content.ReadResourceAsync<OrganizationViewModel>();
        createTheOrganizationBody!.Name.Should().Be("Leavers Ltd");
        createTheOrganizationBody.Slug.Should().Contain("leavers-");
        string organizationId = createTheOrganizationBody.Id;
        string slug = createTheOrganizationBody.Slug;

        // Step 2: Add the member
        using HttpRequestMessage addTheMemberRequest = new(HttpMethod.Post, Routes.Organizations.Members.Replace("{organizationId}", organizationId));
        addTheMemberRequest.Content = new StringContent($$$$"""
        {
          "newUser": {
            "email": "grace@{{{{slug}}}}.example",
            "firstName": "Grace",
            "lastName": "Leaver",
            "password": "Correct-Horse-7",
            "phoneNumber": "+3{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
          },
          "organizationEmail": "grace@{{{{slug}}}}.example",
          "organizationPhone": "+2{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage addTheMemberResponse = await Client.SendAsync(addTheMemberRequest);
        addTheMemberResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonElement addTheMemberBody = await addTheMemberResponse.Content.ReadFromJsonAsync<JsonElement>();
        addTheMemberBody.GetProperty("firstName").GetString().Should().Be("Grace");
        addTheMemberBody.GetProperty("lastName").GetString().Should().Be("Leaver");
        addTheMemberBody.GetProperty("organizationId").ToString().Should().Be(organizationId);
        (addTheMemberBody.GetProperty("organizationEmail").ToString().Contains("grace@leavers-")).Should().BeTrue();
        (addTheMemberBody.GetProperty("organizationPhone").ToString().Contains("+2")).Should().BeTrue();
        addTheMemberBody.GetProperty("status").GetString().Should().Be("Pending");
        string leaverId = addTheMemberBody.GetProperty("userId").ToString();
        string memberId = addTheMemberBody.GetProperty("id").ToString();

        // Step 3: Remove them
        HttpResponseMessage removeThemResponse = await Client.DeleteAsync(Routes.Organizations.Member.Replace("{organizationId}", organizationId).Replace("{memberId}", memberId));
        removeThemResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Step 4: See that they're gone
        HttpResponseMessage seeThatTheyReGoneResponse = await Client.GetAsync(Routes.Organizations.Members.Replace("{organizationId}", organizationId));
        seeThatTheyReGoneResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeThatTheyReGoneBody = await seeThatTheyReGoneResponse.Content.ReadFromJsonAsync<JsonElement>();
        seeThatTheyReGoneBody.GetProperty("data").GetArrayLength().Should().Be(1);
        (!seeThatTheyReGoneBody.GetProperty("data").EnumerateArray().Any(x => x.GetProperty("userId").ToString() == leaverId)).Should().BeTrue();
        (!seeThatTheyReGoneBody.GetProperty("data").EnumerateArray().Any(x => x.GetProperty("id").ToString() == memberId)).Should().BeTrue();
        string adminMemberId = seeThatTheyReGoneBody.GetProperty("data")[0].GetProperty("id").ToString();

        // Step 5: Remove them again
        HttpResponseMessage removeThemAgainResponse = await Client.DeleteAsync(Routes.Organizations.Member.Replace("{organizationId}", organizationId).Replace("{memberId}", memberId));
        removeThemAgainResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement removeThemAgainBody = await removeThemAgainResponse.Content.ReadFromJsonAsync<JsonElement>();
        removeThemAgainBody.GetProperty("code").GetString().Should().Be("organization.member_not_found");

        // Step 6: Remove yourself, the last admin
        HttpResponseMessage removeYourselfTheLastAdminResponse = await Client.DeleteAsync(Routes.Organizations.Member.Replace("{organizationId}", organizationId).Replace("{memberId}", adminMemberId));
        removeYourselfTheLastAdminResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        JsonElement removeYourselfTheLastAdminBody = await removeYourselfTheLastAdminResponse.Content.ReadFromJsonAsync<JsonElement>();
        removeYourselfTheLastAdminBody.GetProperty("code").GetString().Should().Be("organization.last_admin");

        // Step 7: See that you're still a member
        HttpResponseMessage seeThatYouReStillAMemberResponse = await Client.GetAsync(Routes.Organizations.Members.Replace("{organizationId}", organizationId));
        seeThatYouReStillAMemberResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeThatYouReStillAMemberBody = await seeThatYouReStillAMemberResponse.Content.ReadFromJsonAsync<JsonElement>();
        seeThatYouReStillAMemberBody.GetProperty("data").GetArrayLength().Should().Be(1);
        (seeThatYouReStillAMemberBody.GetProperty("data").EnumerateArray().Any(x => x.GetProperty("id").ToString() == adminMemberId)).Should().BeTrue();
        seeThatYouReStillAMemberBody.GetProperty("data")[0].GetProperty("status").GetString().Should().Be("Active");
    }
}
