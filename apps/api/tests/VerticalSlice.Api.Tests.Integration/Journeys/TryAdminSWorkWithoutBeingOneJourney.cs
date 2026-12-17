// Written from apps/api/http/flows/try-an-admin-s-work-without-being-one.http. Edit it and it stops following the flow. (f51855ea)
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class TryAdminSWorkWithoutBeingOneJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Try an admin's work without being one: See who you are → Create a permission → Create a role → See your own permissions → See them signed out")]
    public async Task TryAdminSWorkWithoutBeingOne_CompleteFlow_ShouldSucceed()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string userToken = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        Client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", userToken);

        // Step 1: See who you are
        HttpResponseMessage seeWhoYouAreResponse = await Client.GetAsync(Routes.Users.Current);
        seeWhoYouAreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        UserViewModel? seeWhoYouAreBody = await seeWhoYouAreResponse.Content.ReadResourceAsync<UserViewModel>();
        seeWhoYouAreBody!.Role.Should().Be("SoloUser");
        string userId = seeWhoYouAreBody.Id;

        // Step 2: Create a permission
        HttpResponseMessage createAPermissionResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Permissions.Collection,
            value: new PermissionCreateRequestDTO
            {
                Description = "Not for everyone.",
                Name = $"Do everything {Guid.NewGuid()}",
                PermissionTypes = ["RoleBased"],
                RoleId = null,
            }
        );
        createAPermissionResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JsonElement createAPermissionBody = await createAPermissionResponse.Content.ReadFromJsonAsync<JsonElement>();
        createAPermissionBody.GetProperty("code").GetString().Should().Be("request.forbidden");

        // Step 3: Create a role
        HttpResponseMessage createARoleResponse = await Client.PostAsJsonAsync(
            requestUri: Routes.Roles.Collection,
            value: new RoleCreateDTO
            {
                Description = "Not for everyone.",
                Name = $"Owner of everything {Guid.NewGuid()}",
            }
        );
        createARoleResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JsonElement createARoleBody = await createARoleResponse.Content.ReadFromJsonAsync<JsonElement>();
        createARoleBody.GetProperty("code").GetString().Should().Be("request.forbidden");

        // Step 4: See your own permissions
        HttpResponseMessage seeYourOwnPermissionsResponse = await Client.GetAsync(Routes.Users.Permissions.Replace("{userId}", userId));
        seeYourOwnPermissionsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement seeYourOwnPermissionsBody = await seeYourOwnPermissionsResponse.Content.ReadFromJsonAsync<JsonElement>();
        seeYourOwnPermissionsBody.GetProperty("data").GetArrayLength().Should().Be(0);

        // Step 5: See them signed out
        System.Net.Http.Headers.AuthenticationHeaderValue? signedIn = Client.DefaultRequestHeaders.Authorization;
        Client.DefaultRequestHeaders.Authorization = null;
        HttpResponseMessage seeThemSignedOutResponse = await Client.GetAsync(Routes.Users.Permissions.Replace("{userId}", userId));
        Client.DefaultRequestHeaders.Authorization = signedIn;
        seeThemSignedOutResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        JsonElement seeThemSignedOutBody = await seeThemSignedOutResponse.Content.ReadFromJsonAsync<JsonElement>();
        seeThemSignedOutBody.GetProperty("code").GetString().Should().Be("request.unauthenticated");
    }
}
