// Written from apps/api/http/flows/give-a-member-permissions-through-a-role.http. Edit it and it stops following the flow. (bab28abd)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class GiveMemberPermissionsThroughRoleJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Give a member permissions through a role: Create the organization → Create the role → Create its permission → Add the member with that role → Activate them → See their role → See what they may do")]
    public async Task GiveMemberPermissionsThroughRole_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await CreateSystemAdmin(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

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
          "name": "Finance Ltd",
          "slug": "finance-{{{{Guid.NewGuid()}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createTheOrganizationResponse = await Client.SendAsync(createTheOrganizationRequest);
        createTheOrganizationResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationViewModel? createTheOrganizationBody = await createTheOrganizationResponse.Content.ReadResourceAsync<OrganizationViewModel>();
        createTheOrganizationBody!.Name.Should().Be("Finance Ltd");
        createTheOrganizationBody.Slug.Should().Contain("finance-");
        string organizationId = createTheOrganizationBody.Id;
        string slug = createTheOrganizationBody.Slug;

        // Step 2: Create the role
        using HttpRequestMessage createTheRoleRequest = new(HttpMethod.Post, Routes.Roles.Collection);
        createTheRoleRequest.Content = new StringContent($$$$"""
        {
          "description": "Keeps the books.",
          "name": "Accountant {{{{Guid.NewGuid()}}}}",
          "organizationId": "{{{{organizationId}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createTheRoleResponse = await Client.SendAsync(createTheRoleRequest);
        createTheRoleResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonElement createTheRoleBody = await createTheRoleResponse.Content.ReadFromJsonAsync<JsonElement>();
        (createTheRoleBody.GetProperty("name").ToString().Contains("Accountant")).Should().BeTrue();
        createTheRoleBody.GetProperty("description").GetString().Should().Be("Keeps the books.");
        string roleId = createTheRoleBody.GetProperty("id").ToString();

        // Step 3: Create its permission
        using HttpRequestMessage createItsPermissionRequest = new(HttpMethod.Post, Routes.Permissions.Collection);
        createItsPermissionRequest.Content = new StringContent($$$$"""
        {
          "description": "Send the money.",
          "name": "Pay invoices {{{{Guid.NewGuid()}}}}",
          "permissionTypes": [
            "RoleBased"
          ],
          "roleId": "{{{{roleId}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage createItsPermissionResponse = await Client.SendAsync(createItsPermissionRequest);
        createItsPermissionResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonElement createItsPermissionBody = await createItsPermissionResponse.Content.ReadFromJsonAsync<JsonElement>();
        (createItsPermissionBody.GetProperty("name").ToString().Contains("Pay invoices")).Should().BeTrue();
        createItsPermissionBody.GetProperty("description").GetString().Should().Be("Send the money.");
        createItsPermissionBody.GetProperty("roleId").ToString().Should().Be(roleId);
        string permissionId = createItsPermissionBody.GetProperty("id").ToString();

        // Step 4: Add the member with that role
        using HttpRequestMessage addTheMemberWithThatRoleRequest = new(HttpMethod.Post, Routes.Organizations.Members.Replace("{organizationId}", organizationId));
        addTheMemberWithThatRoleRequest.Content = new StringContent($$$$"""
        {
          "newUser": {
            "email": "penny@{{{{slug}}}}.example",
            "firstName": "Penny",
            "lastName": "Counter",
            "password": "Correct-Horse-7",
            "phoneNumber": "+7{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}"
          },
          "organizationEmail": "penny@{{{{slug}}}}.example",
          "organizationPhone": "+6{{{{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}}}}{{{{Random.Shared.Next(1000)}}}}",
          "roleId": "{{{{roleId}}}}"
        }
        """, Encoding.UTF8, "application/json");
        HttpResponseMessage addTheMemberWithThatRoleResponse = await Client.SendAsync(addTheMemberWithThatRoleRequest);
        addTheMemberWithThatRoleResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        OrganizationMemberViewModel? addTheMemberWithThatRoleBody = await addTheMemberWithThatRoleResponse.Content.ReadResourceAsync<OrganizationMemberViewModel>();
        addTheMemberWithThatRoleBody!.FirstName.Should().Be("Penny");
        addTheMemberWithThatRoleBody.OrganizationId.Should().Be(organizationId);
        addTheMemberWithThatRoleBody.OrganizationEmail.Should().Contain("penny@finance-");
        addTheMemberWithThatRoleBody.OrganizationPhone.Should().Contain("+6");
        string pennyId = addTheMemberWithThatRoleBody.UserId;

        // Step 5: Activate them
        HttpResponseMessage activateThemResponse = await Client.PostAsync(Routes.Users.Activate.Replace("{id}", pennyId), null);
        activateThemResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? activateThemBody = await activateThemResponse.Content.ReadResourceAsync<UserViewModel>();
        activateThemBody!.Id.Should().Be(pennyId);
        activateThemBody.Active.Should().BeTrue();

        // Step 6: See their role
        HttpResponseMessage seeTheirRoleResponse = await Client.GetAsync(Routes.Users.Item.Replace("{id}", pennyId));
        seeTheirRoleResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeTheirRoleBody = await seeTheirRoleResponse.Content.ReadResourceAsync<UserViewModel>();
        seeTheirRoleBody!.Id.Should().Be(pennyId);
        seeTheirRoleBody.RoleId.Should().Be(roleId);
        seeTheirRoleBody.Active.Should().BeTrue();

        // Step 7: See what they may do
        HttpResponseMessage seeWhatTheyMayDoResponse = await Client.GetAsync(Routes.Users.Permissions.Replace("{userId}", pennyId));
        seeWhatTheyMayDoResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeWhatTheyMayDoBody = await seeWhatTheyMayDoResponse.Content.ReadFromJsonAsync<JsonElement>();
        seeWhatTheyMayDoBody.GetProperty("data").GetArrayLength().Should().Be(1);
        seeWhatTheyMayDoBody.GetProperty("data")[0].GetProperty("id").ToString().Should().Be(permissionId);
        seeWhatTheyMayDoBody.GetProperty("data")[0].GetProperty("description").GetString().Should().Be("Send the money.");
    }
}
