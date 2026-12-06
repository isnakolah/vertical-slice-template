using System.Net;
using System.Text.Json;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

/// <summary>What an organization's admin and a system admin do in practice. Who may not is in <c>AccessControlTests</c>.</summary>
public class UserAdministrationJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "Admin journey: an organization's admin adds people, activates them, finds them and reads their permissions")]
    public async Task OrganizationAdmin_ManagesTheirMembers()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        (string pendingId, string pendingEmail, _) = await admin.AddPendingMemberAsync();

        // The list holds their people and nobody else's, whoever else is registered.
        (await IdsOf(admin, Routes.Users.Collection)).Should().BeEquivalentTo([admin.UserId, member.UserId, pendingId]);
        (await IdsOf(admin, $"{Routes.Users.Collection}?q={Uri.EscapeDataString(pendingEmail)}")).Should().Equal(pendingId);

        (await admin.Client.PostAsync(Routes.Users.Activate.Replace("{id}", pendingId), null)).StatusCode.Should().Be(HttpStatusCode.OK);

        foreach (string userId in new[] { member.UserId, pendingId })
        {
            (await admin.Client.GetAsync(Routes.Users.Item.Replace("{id}", userId))).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.Client.GetAsync(Routes.Users.Permissions.Replace("{userId}", userId))).StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    [Fact(DisplayName = "Admin journey: a system admin creates a role for an organization and a permission on it, and the admin gives it to a new member")]
    public async Task SystemAdmin_SetsUpARole()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        string roleId = await Create(Routes.Roles.Collection, new { Name = "Editor", Description = "Edits things", admin.OrganizationId });
        string permissionName = $"Edit{Guid.NewGuid():N}";
        await Create(Routes.Permissions.Collection, new { Name = permissionName, Description = "Edits", RoleId = roleId, PermissionTypes = new[] { "RoleBased" } });

        (string memberId, _, _) = await admin.AddPendingMemberAsync(roleId);

        JsonElement member = await admin.Client.GetFromJsonAsync<JsonElement>(Routes.Users.Item.Replace("{id}", memberId));
        member.GetProperty("roleId").GetString().Should().Be(roleId);

        // A pending member's permissions are a 404 until they're activated.
        (await admin.Client.PostAsync(Routes.Users.Activate.Replace("{id}", memberId), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.Client.GetStringAsync(Routes.Users.Permissions.Replace("{userId}", memberId))).Should().Contain(permissionName);

        async Task<string> Create(string route, object body)
        {
            HttpResponseMessage response = await systemAdmin.Client.PostAsJsonAsync(route, body);
            response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync());

            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
        }
    }

    private static async Task<string[]> IdsOf(TestAccount caller, string uri)
    {
        JsonElement page = await caller.Client.GetFromJsonAsync<JsonElement>(uri);

        return page.GetProperty("data").EnumerateArray().Select(user => user.GetProperty("id").GetString()!).ToArray();
    }
}
