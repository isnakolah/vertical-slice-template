// Written from apps/api/http/flows/edit-a-permission.http. Edit it and it stops following the flow. (3143b4a7)
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class EditPermissionJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Edit a permission: See which types there are → Create the permission → Open it → Rewrite its description → Change it from the old version → Change it from any version → Read it back → Create another with the same name")]
    public async Task EditPermission_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await CreateSystemAdmin(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        // Step 1: See which types there are
        HttpResponseMessage seeWhichTypesThereAreResponse = await Client.GetAsync(Routes.Permissions.Types);
        seeWhichTypesThereAreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeWhichTypesThereAreBody = await seeWhichTypesThereAreResponse.Content.ReadFromJsonAsync<JsonElement>();
        seeWhichTypesThereAreBody.GetProperty("data").GetArrayLength().Should().Be(4);
        seeWhichTypesThereAreBody.GetProperty("data")[0].GetString().Should().Be("RoleBased");

        // Step 2: Create the permission
        HttpResponseMessage createThePermissionResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Permissions.Collection,
            value: new PermissionCreateRequestDTO
            {
                Description = "Save a report as a file.",
                Name = $"Export reports {Guid.NewGuid()}",
                PermissionTypes = ["RoleBased"],
                RoleId = null,
            }
        );
        createThePermissionResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonElement createThePermissionBody = await createThePermissionResponse.Content.ReadFromJsonAsync<JsonElement>();
        (createThePermissionBody.GetProperty("name").ToString().Contains("Export reports")).Should().BeTrue();
        createThePermissionBody.GetProperty("description").GetString().Should().Be("Save a report as a file.");
        string permissionId = createThePermissionBody.GetProperty("id").ToString();
        string permissionName = createThePermissionBody.GetProperty("name").ToString();

        // Step 3: Open it
        HttpResponseMessage openItResponse = await Client.GetAsync(Routes.Permissions.Item.Replace("{id}", permissionId));
        openItResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement openItBody = await openItResponse.Content.ReadFromJsonAsync<JsonElement>();
        openItBody.GetProperty("id").ToString().Should().Be(permissionId);
        openItBody.GetProperty("name").ToString().Should().Be(permissionName);
        openItBody.GetProperty("description").GetString().Should().Be("Save a report as a file.");
        string firstVersion = openItResponse.Headers.GetValues("ETag").First();

        // Step 4: Rewrite its description
        using HttpRequestMessage rewriteItsDescriptionRequest = new(HttpMethod.Put, Routes.Permissions.Item.Replace("{id}", permissionId));
        rewriteItsDescriptionRequest.Headers.TryAddWithoutValidation("If-Match", $"{firstVersion}");
        rewriteItsDescriptionRequest.Content = JsonContent.Create(new PermissionUpdateRequestDTO { Description = "Save a report as PDF." });
        HttpResponseMessage rewriteItsDescriptionResponse = await Client.SendAsync(rewriteItsDescriptionRequest);
        rewriteItsDescriptionResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement rewriteItsDescriptionBody = await rewriteItsDescriptionResponse.Content.ReadFromJsonAsync<JsonElement>();
        rewriteItsDescriptionBody.GetProperty("id").ToString().Should().Be(permissionId);
        rewriteItsDescriptionBody.GetProperty("description").GetString().Should().Be("Save a report as PDF.");

        // Step 5: Change it from the old version
        using HttpRequestMessage changeItFromTheOldVersionRequest = new(HttpMethod.Patch, Routes.Permissions.Item.Replace("{id}", permissionId));
        changeItFromTheOldVersionRequest.Headers.TryAddWithoutValidation("If-Match", $"{firstVersion}");
        changeItFromTheOldVersionRequest.Content = new StringContent("""
        {
          "description": "Too late."
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage changeItFromTheOldVersionResponse = await Client.SendAsync(changeItFromTheOldVersionRequest);
        changeItFromTheOldVersionResponse.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        JsonElement changeItFromTheOldVersionBody = await changeItFromTheOldVersionResponse.Content.ReadFromJsonAsync<JsonElement>();
        changeItFromTheOldVersionBody.GetProperty("code").GetString().Should().Be("request.precondition_failed");

        // Step 6: Change it from any version
        using HttpRequestMessage changeItFromAnyVersionRequest = new(HttpMethod.Patch, Routes.Permissions.Item.Replace("{id}", permissionId));
        changeItFromAnyVersionRequest.Content = new StringContent("""
        {
          "description": "Save a report as PDF or CSV."
        }
        """, Encoding.UTF8, "application/merge-patch+json");
        HttpResponseMessage changeItFromAnyVersionResponse = await Client.SendAsync(changeItFromAnyVersionRequest);
        changeItFromAnyVersionResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement changeItFromAnyVersionBody = await changeItFromAnyVersionResponse.Content.ReadFromJsonAsync<JsonElement>();
        changeItFromAnyVersionBody.GetProperty("id").ToString().Should().Be(permissionId);
        changeItFromAnyVersionBody.GetProperty("description").GetString().Should().Be("Save a report as PDF or CSV.");

        // Step 7: Read it back
        HttpResponseMessage readItBackResponse = await Client.GetAsync(Routes.Permissions.Item.Replace("{id}", permissionId));
        readItBackResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement readItBackBody = await readItBackResponse.Content.ReadFromJsonAsync<JsonElement>();
        readItBackBody.GetProperty("id").ToString().Should().Be(permissionId);
        readItBackBody.GetProperty("name").ToString().Should().Be(permissionName);
        readItBackBody.GetProperty("description").GetString().Should().Be("Save a report as PDF or CSV.");

        // Step 8: Create another with the same name
        HttpResponseMessage createAnotherWithTheSameNameResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Permissions.Collection,
            value: new PermissionCreateRequestDTO
            {
                Description = "A copy.",
                Name = $"{permissionName}",
                PermissionTypes = ["RoleBased"],
                RoleId = null,
            }
        );
        createAnotherWithTheSameNameResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        JsonElement createAnotherWithTheSameNameBody = await createAnotherWithTheSameNameResponse.Content.ReadFromJsonAsync<JsonElement>();
        createAnotherWithTheSameNameBody.GetProperty("code").GetString().Should().Be("auth.permission_name_taken");
    }
}
