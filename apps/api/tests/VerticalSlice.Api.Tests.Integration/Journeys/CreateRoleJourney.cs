// Written from apps/api/http/flows/create-a-role.http. Edit it and it stops following the flow. (946917eb)
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class CreateRoleJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Create a role: Create the role → Open it → Create another with the same name → Create one without a name → Open it signed out")]
    public async Task CreateRole_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await CreateSystemAdmin(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Step 1: Create the role
        HttpResponseMessage createTheRoleResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Roles.Collection,
            value: new RoleCreateDTO { Description = "Leads a team.", Name = $"Team lead {Guid.NewGuid()}" }
        );
        createTheRoleResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonElement createTheRoleBody = await createTheRoleResponse.Content.ReadFromJsonAsync<JsonElement>();
        (createTheRoleBody.GetProperty("name").ToString().Contains("Team lead")).Should().BeTrue();
        createTheRoleBody.GetProperty("description").GetString().Should().Be("Leads a team.");
        string roleId = createTheRoleBody.GetProperty("id").ToString();
        string roleName = createTheRoleBody.GetProperty("name").ToString();

        // Step 2: Open it
        HttpResponseMessage openItResponse = await Client.GetAsync(Routes.Roles.Item.Replace("{id}", roleId));
        openItResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement openItBody = await openItResponse.Content.ReadFromJsonAsync<JsonElement>();
        openItBody.GetProperty("id").ToString().Should().Be(roleId);
        openItBody.GetProperty("name").ToString().Should().Be(roleName);
        openItBody.GetProperty("description").GetString().Should().Be("Leads a team.");

        // Step 3: Create another with the same name
        HttpResponseMessage createAnotherWithTheSameNameResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Roles.Collection,
            value: new RoleCreateDTO { Description = "A copy.", Name = $"{roleName}" }
        );
        createAnotherWithTheSameNameResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        JsonElement createAnotherWithTheSameNameBody = await createAnotherWithTheSameNameResponse.Content.ReadFromJsonAsync<JsonElement>();
        createAnotherWithTheSameNameBody.GetProperty("code").GetString().Should().Be("auth.role_name_taken");

        // Step 4: Create one without a name
        HttpResponseMessage createOneWithoutANameResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Roles.Collection,
            value: new RoleCreateDTO { Description = "Nameless.", Name = "" }
        );
        createOneWithoutANameResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement createOneWithoutANameBody = await createOneWithoutANameResponse.Content.ReadFromJsonAsync<JsonElement>();
        createOneWithoutANameBody.GetProperty("code").GetString().Should().Be("request.invalid");
        (createOneWithoutANameBody.GetProperty("errors").GetProperty("name").ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)).Should().BeTrue();

        // Step 5: Open it signed out
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage openItSignedOutResponse = await Client.GetAsync(Routes.Roles.Item.Replace("{id}", roleId));
        Client.DefaultRequestHeaders.Authorization = signedIn;
        openItSignedOutResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement openItSignedOutBody = await openItSignedOutResponse.Content.ReadFromJsonAsync<JsonElement>();
        openItSignedOutBody.GetProperty("code").GetString().Should().Be("request.unauthenticated");
    }
}
