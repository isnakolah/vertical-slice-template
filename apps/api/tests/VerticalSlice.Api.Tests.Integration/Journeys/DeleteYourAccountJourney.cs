// Written from apps/api/http/flows/delete-your-account.http. Edit it and it stops following the flow. (88ce4866)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class DeleteYourAccountJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Delete your account: Sign up → Create an organization → Find yourself among its members → Delete your account → Open it after that → Sign in after that")]
    public async Task DeleteYourAccount_CompleteFlow_ShouldSucceed()
    {
        // Step 1: Sign up
        using HttpRequestMessage signUpRequest = new(HttpMethod.Post, Routes.Auth.Register);
        signUpRequest.Content = new StringContent($$$$"""
        {
          "email": "flows.leaver@example.com",
          "firstName": "Lena",
          "lastName": "Leaver",
          "password": "Correct-Horse-7",
          "phoneNumber": "+5{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signUpResponse = await Client.SendAsync(signUpRequest);
        signUpResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        UserViewModel? signUpBody = await signUpResponse.Content.ReadResourceAsync<UserViewModel>();
        signUpBody!.FirstName.Should().Be("Lena");
        signUpBody.LastName.Should().Be("Leaver");
        signUpBody.Email.Should().Be("flows.leaver@example.com");
        signUpBody.PhoneNumber.Should().Contain("+5");

        // The steps from here on are sent as the new account, as the flow's Leaver profile signs in.
        Client.SetBearerToken(await Client.LoginAsync("flows.leaver@example.com", "Correct-Horse-7"));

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
          "name": "Leaver Ltd",
          "slug": "leaver-{{{{Guid.NewGuid()}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createAnOrganizationResponse = await Client.SendAsync(createAnOrganizationRequest);
        createAnOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationViewModel? createAnOrganizationBody = await createAnOrganizationResponse.Content.ReadResourceAsync<OrganizationViewModel>();
        createAnOrganizationBody!.Name.Should().Be("Leaver Ltd");
        createAnOrganizationBody.Slug.Should().Contain("leaver-");
        string organizationId = createAnOrganizationBody.Id;

        // Step 3: Find yourself among its members
        HttpResponseMessage findYourselfAmongItsMembersResponse = await Client.GetAsync(Routes.Organizations.Members.Replace("{organizationId}", organizationId));
        findYourselfAmongItsMembersResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement findYourselfAmongItsMembersBody = await findYourselfAmongItsMembersResponse.Content.ReadFromJsonAsync<JsonElement>();
        findYourselfAmongItsMembersBody.GetProperty("data").GetArrayLength().Should().Be(1);
        findYourselfAmongItsMembersBody.GetProperty("data")[0].GetProperty("organizationId").ToString().Should().Be(organizationId);
        string userId = findYourselfAmongItsMembersBody.GetProperty("data")[0].GetProperty("userId").ToString();

        // Step 4: Delete your account
        HttpResponseMessage deleteYourAccountResponse = await Client.DeleteAsync(Routes.Users.Item.Replace("{id}", userId));
        deleteYourAccountResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Step 5: Open it after that
        HttpResponseMessage openItAfterThatResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", userId));
        openItAfterThatResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        JsonElement openItAfterThatBody = await openItAfterThatResponse.Content.ReadFromJsonAsync<JsonElement>();
        openItAfterThatBody.GetProperty("code").GetString().Should().Be("user.not_found");

        // Step 6: Sign in after that
        Client.DefaultRequestHeaders.Authorization = null;
        using HttpRequestMessage signInAfterThatRequest = new(HttpMethod.Post, Routes.Auth.Login);
        signInAfterThatRequest.Content = new StringContent("""
        {
          "email": "flows.leaver@example.com",
          "password": "Correct-Horse-7"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage signInAfterThatResponse = await Client.SendAsync(signInAfterThatRequest);
        signInAfterThatResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement signInAfterThatBody = await signInAfterThatResponse.Content.ReadFromJsonAsync<JsonElement>();
        signInAfterThatBody.GetProperty("code").GetString().Should().Be("auth.invalid_credentials");
    }
}
