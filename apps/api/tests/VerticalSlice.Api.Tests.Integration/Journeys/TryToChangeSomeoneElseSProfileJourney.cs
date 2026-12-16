// Written from apps/api/http/flows/try-to-change-someone-else-s-profile.http. Edit it and it stops following the flow. (2bb6b002)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class TryToChangeSomeoneElseSProfileJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Try to change someone else's profile: Create the organization → Add a member → Activate them → Replace their profile → Change their email → Delete their account → See that nothing changed")]
    public async Task TryToChangeSomeoneElseSProfile_CompleteFlow_ShouldSucceed()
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
          "name": "Privacy Ltd",
          "slug": "privacy-{{{{Guid.NewGuid()}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createTheOrganizationResponse = await Client.SendAsync(createTheOrganizationRequest);
        createTheOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationViewModel? createTheOrganizationBody = await createTheOrganizationResponse.Content.ReadResourceAsync<OrganizationViewModel>();
        createTheOrganizationBody!.Name.Should().Be("Privacy Ltd");
        createTheOrganizationBody.Slug.Should().Contain("privacy-");
        string organizationId = createTheOrganizationBody.Id;
        string slug = createTheOrganizationBody.Slug;

        // Step 2: Add a member
        using HttpRequestMessage addAMemberRequest = new(HttpMethod.Post, Routes.Organizations.Members.Replace("{organizationId}", organizationId));
        addAMemberRequest.Content = new StringContent($$$$"""
        {
          "newUser": {
            "email": "pia@{{{{slug}}}}.example",
            "firstName": "Pia",
            "lastName": "Private",
            "password": "Correct-Horse-7",
            "phoneNumber": "+9{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
          },
          "organizationEmail": "pia@{{{{slug}}}}.example",
          "organizationPhone": "+8{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage addAMemberResponse = await Client.SendAsync(addAMemberRequest);
        addAMemberResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationMemberViewModel? addAMemberBody = await addAMemberResponse.Content.ReadResourceAsync<OrganizationMemberViewModel>();
        addAMemberBody!.FirstName.Should().Be("Pia");
        addAMemberBody.OrganizationId.Should().Be(organizationId);
        addAMemberBody.OrganizationEmail.Should().Contain("pia@privacy-");
        addAMemberBody.OrganizationPhone.Should().Contain("+8");
        string piaEmail = addAMemberBody.OrganizationEmail;
        string piaId = addAMemberBody.UserId;

        // Step 3: Activate them
        HttpResponseMessage activateThemResponse = await Client.PostAsync(Routes.Users.Activate.Replace("{id}", piaId), null);
        activateThemResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? activateThemBody = await activateThemResponse.Content.ReadResourceAsync<UserViewModel>();
        activateThemBody!.Id.Should().Be(piaId);
        activateThemBody.Active.Should().BeTrue();

        // Step 4: Replace their profile
        HttpResponseMessage replaceTheirProfileResponse = await Client.PutAsJsonAsync(
            requestUri: Routes.Users.Item.Replace("{id}", piaId),
            value: new UserUpdateRequestDTO
            {
                Email = $"taken-{Guid.NewGuid()}@example.com",
                FirstName = "Not",
                LastName = "Pia",
                PhoneNumber = "+15550100999",
                ProfileImageUrl = "https://app.example.com/people/pia.png",
            }
        );
        replaceTheirProfileResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JsonElement replaceTheirProfileBody = await replaceTheirProfileResponse.Content.ReadFromJsonAsync<JsonElement>();
        replaceTheirProfileBody.GetProperty("code").GetString().Should().Be("request.forbidden");

        // Step 5: Change their email
        using HttpRequestMessage changeTheirEmailRequest = new(HttpMethod.Patch, Routes.Users.Item.Replace("{id}", piaId));
        changeTheirEmailRequest.Content = new StringContent($$$$"""
        {
          "email": "taken-{{{{Guid.NewGuid()}}}}@example.com"
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage changeTheirEmailResponse = await Client.SendAsync(changeTheirEmailRequest);
        changeTheirEmailResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JsonElement changeTheirEmailBody = await changeTheirEmailResponse.Content.ReadFromJsonAsync<JsonElement>();
        changeTheirEmailBody.GetProperty("code").GetString().Should().Be("request.forbidden");

        // Step 6: Delete their account
        HttpResponseMessage deleteTheirAccountResponse = await Client.DeleteAsync(Routes.Users.Item.Replace("{id}", piaId));
        deleteTheirAccountResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JsonElement deleteTheirAccountBody = await deleteTheirAccountResponse.Content.ReadFromJsonAsync<JsonElement>();
        deleteTheirAccountBody.GetProperty("code").GetString().Should().Be("request.forbidden");

        // Step 7: See that nothing changed
        HttpResponseMessage seeThatNothingChangedResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", piaId));
        seeThatNothingChangedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeThatNothingChangedBody = await seeThatNothingChangedResponse.Content.ReadResourceAsync<UserViewModel>();
        seeThatNothingChangedBody!.Id.Should().Be(piaId);
        seeThatNothingChangedBody.FirstName.Should().Be("Pia");
        seeThatNothingChangedBody.LastName.Should().Be("Private");
        seeThatNothingChangedBody.Email.Should().Be(piaEmail);
        seeThatNothingChangedBody.Active.Should().BeTrue();
    }
}
