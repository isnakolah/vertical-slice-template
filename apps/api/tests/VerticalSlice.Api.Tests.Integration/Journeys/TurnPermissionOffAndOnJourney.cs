// Written from apps/api/http/flows/turn-a-permission-off-and-on.http. Edit it and it stops following the flow. (8493c215)
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class TurnPermissionOffAndOnJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Turn a permission off and on: Create the permission → Turn it off → Read it back as off → Turn it on → Read it back as on → Turn it off signed out")]
    public async Task TurnPermissionOffAndOn_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await CreateSystemAdmin(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Step 1: Create the permission
        HttpResponseMessage createThePermissionResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Permissions.Collection,
            value: new PermissionCreateRequestDTO
            {
                Description = "Say yes to an invoice.",
                Name = $"Approve invoices {Guid.NewGuid()}",
                PermissionTypes = ["RoleBased"],
                RoleId = null,
            }
        );
        createThePermissionResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonElement createThePermissionBody = await createThePermissionResponse.Content.ReadFromJsonAsync<JsonElement>();
        (createThePermissionBody.GetProperty("name").ToString().Contains("Approve invoices")).Should().BeTrue();
        createThePermissionBody.GetProperty("description").GetString().Should().Be("Say yes to an invoice.");
        string permissionId = createThePermissionBody.GetProperty("id").ToString();

        // Step 2: Turn it off
        HttpResponseMessage turnItOffResponse = await Client.PostAsync(Routes.Permissions.Deactivate.Replace("{id}", permissionId), null);
        turnItOffResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement turnItOffBody = await turnItOffResponse.Content.ReadFromJsonAsync<JsonElement>();
        turnItOffBody.GetProperty("id").ToString().Should().Be(permissionId);
        turnItOffBody.GetProperty("active").GetBoolean().Should().Be(false);

        // Step 3: Read it back as off
        HttpResponseMessage readItBackAsOffResponse = await Client.GetAsync(Routes.Permissions.Item.Replace("{id}", permissionId));
        readItBackAsOffResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement readItBackAsOffBody = await readItBackAsOffResponse.Content.ReadFromJsonAsync<JsonElement>();
        readItBackAsOffBody.GetProperty("id").ToString().Should().Be(permissionId);
        readItBackAsOffBody.GetProperty("active").GetBoolean().Should().Be(false);

        // Step 4: Turn it on
        HttpResponseMessage turnItOnResponse = await Client.PostAsync(Routes.Permissions.Activate.Replace("{id}", permissionId), null);
        turnItOnResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement turnItOnBody = await turnItOnResponse.Content.ReadFromJsonAsync<JsonElement>();
        turnItOnBody.GetProperty("id").ToString().Should().Be(permissionId);
        turnItOnBody.GetProperty("active").GetBoolean().Should().Be(true);

        // Step 5: Read it back as on
        HttpResponseMessage readItBackAsOnResponse = await Client.GetAsync(Routes.Permissions.Item.Replace("{id}", permissionId));
        readItBackAsOnResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement readItBackAsOnBody = await readItBackAsOnResponse.Content.ReadFromJsonAsync<JsonElement>();
        readItBackAsOnBody.GetProperty("id").ToString().Should().Be(permissionId);
        readItBackAsOnBody.GetProperty("active").GetBoolean().Should().Be(true);

        // Step 6: Turn it off signed out
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage turnItOffSignedOutResponse = await Client.PostAsync(Routes.Permissions.Deactivate.Replace("{id}", permissionId), null);
        Client.DefaultRequestHeaders.Authorization = signedIn;
        turnItOffSignedOutResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement turnItOffSignedOutBody = await turnItOffSignedOutResponse.Content.ReadFromJsonAsync<JsonElement>();
        turnItOffSignedOutBody.GetProperty("code").GetString().Should().Be("request.unauthenticated");
    }
}
