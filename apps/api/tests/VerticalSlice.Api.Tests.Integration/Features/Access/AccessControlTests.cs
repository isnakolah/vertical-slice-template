using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.Access;

/// <summary>
/// Who can do what (see <see cref="ICurrentUserAccess"/>), tried as the wrong person. Four people take part: an
/// organization's <b>admin</b>, an ordinary <b>member</b> of it, a <b>stranger</b> who is the admin of another
/// organization, and a <b>system admin</b>. A stranger gets exactly what an ID that doesn't exist gets.
/// </summary>
public class AccessControlTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    private static readonly object Profile = new
    {
        FirstName = "Changed",
        LastName = "Changed",
        Email = "changed@example.com",
        PhoneNumber = "+254700000001",
        ProfileImageUrl = "https://example.com/avatar.png",
    };

    // --- Users ---

    [Fact(DisplayName = "Access: a stranger can't see, edit, delete or activate a user, and can't tell they exist")]
    public async Task Stranger_CannotReachAUser()
    {
        TestAccount owner = await TestAccount.SignUpAsync(_factory);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);

        foreach ((HttpMethod method, string route, object? body) in UserRequests())
        {
            JsonElement theirs = await ProblemOf(await SendAsync(stranger, method, route, owner.UserId, body), HttpStatusCode.NotFound, "user.not_found");
            JsonElement missing = await ProblemOf(await SendAsync(stranger, method, route, FakeData.UnknownId, body), HttpStatusCode.NotFound, "user.not_found");

            theirs.GetProperty("title").GetString().Should().Be(missing.GetProperty("title").GetString(), because: $"{method} {route} must not tell the two apart");
        }

        // Nothing happened to them.
        JsonElement me = await owner.Client.GetFromJsonAsync<JsonElement>(Routes.Users.Current);
        me.GetProperty("email").GetString().Should().BeEquivalentTo(owner.Email);
    }

    [Fact(DisplayName = "Access: someone in your organization can see you, but not edit, delete or activate you")]
    public async Task Member_CanSeeButNotChangeAnother()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);

        (await member.Client.GetAsync(Routes.Users.Item.Replace("{id}", admin.UserId))).StatusCode.Should().Be(HttpStatusCode.OK);

        foreach ((HttpMethod method, string route, object? body) in UserRequests().Where(request => request.Route != Routes.Users.Item || request.Method != HttpMethod.Get))
            await ProblemOf(await SendAsync(member, method, route, admin.UserId, body), HttpStatusCode.Forbidden, "request.forbidden");
    }

    [Theory(DisplayName = "Access: not even an organization's admin or a system admin can edit or delete someone else's account")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Admins_CannotEditOrDeleteAnAccount(bool asSystemAdmin)
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        TestAccount caller = asSystemAdmin ? await TestAccount.SignUpSystemAdminAsync(_factory) : admin;

        await ProblemOf(await SendAsync(caller, HttpMethod.Put, Routes.Users.Item, member.UserId, Profile), HttpStatusCode.Forbidden, "request.forbidden");
        await ProblemOf(await SendAsync(caller, HttpMethod.Patch, Routes.Users.Item, member.UserId, new { firstName = "Changed" }), HttpStatusCode.Forbidden, "request.forbidden");
        await ProblemOf(await SendAsync(caller, HttpMethod.Delete, Routes.Users.Item, member.UserId, null), HttpStatusCode.Forbidden, "request.forbidden");
    }

    [Fact(DisplayName = "Access: you can edit and delete yourself")]
    public async Task Self_CanEditAndDelete()
    {
        TestAccount owner = await TestAccount.SignUpAsync(_factory);

        (await SendAsync(owner, HttpMethod.Patch, Routes.Users.Item, owner.UserId, new { firstName = "Changed" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(owner, HttpMethod.Delete, Routes.Users.Item, owner.UserId, null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact(DisplayName = "Access: the user list holds you and your organization's people, and everyone for a system admin")]
    public async Task UserList_IsScoped()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        (await ListedAsync(admin)).Should().BeEquivalentTo([admin.UserId, member.UserId]);
        (await ListedAsync(member)).Should().BeEquivalentTo([admin.UserId, member.UserId]);
        (await ListedAsync(stranger)).Should().BeEquivalentTo([stranger.UserId]);
        // Each by email: tests running beside this one add people, so everyone needn't fit on one page.
        foreach (TestAccount anyone in new[] { admin, member, stranger, systemAdmin })
            (await ListedAsync(systemAdmin, $"q={Uri.EscapeDataString(anyone.Email)}")).Should().Contain(anyone.UserId);

        // Searching doesn't reach further than listing.
        JsonElement search = await stranger.Client.GetFromJsonAsync<JsonElement>($"{Routes.Users.Collection}?q={Uri.EscapeDataString(admin.Email)}");
        search.GetProperty("data").GetArrayLength().Should().Be(0);
    }

    [Fact(DisplayName = "Access: a pending member of your organization can't see it, or anyone in it")]
    public async Task PendingMember_SeesNothing()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        (string pendingId, _, _) = await admin.AddPendingMemberAsync();

        (await admin.Client.GetAsync(Routes.Users.Item.Replace("{id}", pendingId))).StatusCode.Should().Be(HttpStatusCode.OK, because: "the admin has to see who they're about to activate");

        using IServiceScope scope = _factory.Services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ApplicationUserId id = pendingId;
        CurrentUserAccess access = new CurrentUserAccess(dbContext, new TestUser(id));

        (await (await access.VisibleUsersAsync(CancellationToken.None)).Select(user => user.Id).ToArrayAsync()).Should().Equal(id);
        (await (await access.VisibleOrganizationsAsync(CancellationToken.None)).CountAsync()).Should().Be(0);
    }

    [Fact(DisplayName = "Access: a system admin who is deactivated, or no longer one, has no more power than anyone")]
    public async Task SystemAdmin_StopsAtOnce()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        (await systemAdmin.Client.PostAsJsonAsync(Routes.Roles.Collection, NewRole())).StatusCode.Should().Be(HttpStatusCode.Created);

        (await SystemAdminCommand.RunAsync(["revoke-system-admin", systemAdmin.Email], _factory.Services)).Should().Be(0);

        // The same access token as before: the role is read from the database, not from the token.
        await ProblemOf(await systemAdmin.Client.PostAsJsonAsync(Routes.Roles.Collection, NewRole()), HttpStatusCode.Forbidden, "request.forbidden");
    }

    [Fact(DisplayName = "Access: a user's permissions and features are theirs and their admins' to read")]
    public async Task PermissionsAndFeatures_AreSelfOrAdmin()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        TestAccount colleague = await admin.AddMemberAsync(_factory);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        foreach (string route in new[] { Routes.Users.Permissions, Routes.Features.User })
        {
            string url = route.Replace("{userId}", member.UserId);

            (await member.Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await systemAdmin.Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);

            // After the member's and the admin's: a response cached for them isn't served to someone who may not see it.
            await ProblemOf(await colleague.Client.GetAsync(url), HttpStatusCode.Forbidden, "request.forbidden");
            await ProblemOf(await stranger.Client.GetAsync(url), HttpStatusCode.NotFound, "user.not_found");
        }
    }

    // --- Organizations ---

    [Fact(DisplayName = "Access: only an admin adds members; a stranger's organization is a 404")]
    public async Task AddMember_NeedsAnAdmin()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        string members = Routes.Organizations.Members.Replace("{organizationId}", admin.OrganizationId);

        Task<HttpResponseMessage> Add(TestAccount caller) =>
            caller.Client.PostAsJsonAsync(members, TestAccount.MemberRequest(FakeData.FakeUserCreateRequestDTO.Generate()));

        await ProblemOf(await Add(member), HttpStatusCode.Forbidden, "request.forbidden");
        await ProblemOf(await Add(stranger), HttpStatusCode.NotFound, "organization.not_found");
        (await Add(systemAdmin)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact(DisplayName = "Access: activating a member activates their membership, so they can see their organization")]
    public async Task Activate_LetsTheMemberIn()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);

        member.OrganizationId.Should().Be(admin.OrganizationId);
        (await member.Client.GetAsync(Routes.Organizations.Item.Replace("{id}", admin.OrganizationId))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "Access: a new member's role must be the organization's own")]
    public async Task AddMember_RoleMustBelongToTheOrganization()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);
        string ownRole = await RoleOf(admin);
        string foreignRole = await RoleOf(stranger);

        (string memberId, _, _) = await admin.AddPendingMemberAsync(ownRole);
        JsonElement member = await admin.Client.GetFromJsonAsync<JsonElement>(Routes.Users.Item.Replace("{id}", memberId));
        member.GetProperty("roleId").GetString().Should().Be(ownRole);

        HttpResponseMessage refused = await admin.Client.PostAsJsonAsync(
            Routes.Organizations.Members.Replace("{organizationId}", admin.OrganizationId),
            TestAccount.MemberRequest(FakeData.FakeUserCreateRequestDTO.Generate(), foreignRole));

        JsonElement problem = await ProblemOf(refused, HttpStatusCode.BadRequest, "organization.role_not_found");
        problem.GetProperty("errors").TryGetProperty("roleId", out _).Should().BeTrue();

        static async Task<string> RoleOf(TestAccount account) =>
            (await account.Client.GetFromJsonAsync<JsonElement>(Routes.Users.Current)).GetProperty("roleId").GetString()!;
    }

    // --- Features ---

    [Fact(DisplayName = "Access: only an admin sets an organization's or a member's features")]
    public async Task FeatureStates_NeedAnAdmin()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);

        string organization = Routes.Features.OrganizationState.Replace("{featureId}", featureId.ToString()).Replace("{organizationId}", admin.OrganizationId);
        string user = Routes.Features.UserState.Replace("{featureId}", featureId.ToString()).Replace("{userId}", member.UserId);
        object on = new { Enabled = true };

        // Not even for themselves: the member could switch on what their organization has off.
        await ProblemOf(await member.Client.PutAsJsonAsync(organization, on), HttpStatusCode.Forbidden, "request.forbidden");
        await ProblemOf(await member.Client.PutAsJsonAsync(user, on), HttpStatusCode.Forbidden, "request.forbidden");

        await ProblemOf(await stranger.Client.PutAsJsonAsync(organization, on), HttpStatusCode.NotFound, "organization.not_found");
        await ProblemOf(await stranger.Client.PutAsJsonAsync(user, on), HttpStatusCode.NotFound, "user.not_found");
        await ProblemOf(await stranger.Client.GetAsync(Routes.Features.Organization.Replace("{organizationId}", admin.OrganizationId)), HttpStatusCode.NotFound, "organization.not_found");

        (await admin.Client.PutAsJsonAsync(organization, on)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.Client.PutAsJsonAsync(user, on)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // --- System administration ---

    [Fact(DisplayName = "Access: only a system admin manages roles, permissions and kill switches")]
    public async Task SystemAdministration_NeedsASystemAdmin()
    {
        // The admin of an organization: as much as anyone who registers is.
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        string permissionId = await systemAdmin.Client.CreatePermission();
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);
        string killSwitch = Routes.Features.KillSwitch.Replace("{featureId}", featureId.ToString());

        (HttpMethod Method, string Url, object? Body)[] requests =
        [
            (HttpMethod.Post, Routes.Roles.Collection, NewRole()),
            (HttpMethod.Post, Routes.Permissions.Collection, new { Name = $"P{Guid.NewGuid():N}", Description = "d", RoleId = (string?)null, PermissionTypes = new[] { "RoleBased" } }),
            (HttpMethod.Put, Routes.Permissions.Item.Replace("{id}", permissionId), new { Description = "changed" }),
            (HttpMethod.Patch, Routes.Permissions.Item.Replace("{id}", permissionId), new { description = "changed" }),
            (HttpMethod.Post, Routes.Permissions.Activate.Replace("{id}", permissionId), null),
            (HttpMethod.Post, Routes.Permissions.Deactivate.Replace("{id}", permissionId), null),
            (HttpMethod.Put, killSwitch, new { Active = false }),
            // Refused before the request is looked at: someone who may not send it learns nothing about its rules.
            (HttpMethod.Put, killSwitch, new { }),
            (HttpMethod.Put, Routes.Features.KillSwitch.Replace("{featureId}", FakeData.UnknownId), new { Active = false }),
        ];

        foreach ((HttpMethod method, string url, object? body) in requests)
            await ProblemOf(await SendAsync(admin, method, url, "", body), HttpStatusCode.Forbidden, "request.forbidden");

        JsonElement unchanged = await systemAdmin.Client.GetFromJsonAsync<JsonElement>(Routes.Permissions.Item.Replace("{id}", permissionId));
        unchanged.GetProperty("description").GetString().Should().NotBe("changed");

        (await SendAsync(systemAdmin, HttpMethod.Put, killSwitch, "", new { Active = false })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "Access: a system admin creates a role for any organization, and its members can read it")]
    public async Task SystemAdmin_CreatesARoleForAnOrganization()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        HttpResponseMessage created = await systemAdmin.Client.PostAsJsonAsync(
            Routes.Roles.Collection, new { Name = "Editor", Description = "Edits things", OrganizationId = admin.OrganizationId });

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        string role = created.Headers.Location!.ToString();

        (await admin.Client.GetAsync(role)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await stranger.Client.GetAsync(role)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory(DisplayName = "grant-system-admin: a wrong use, or someone who isn't registered, changes nothing and exits with an error")]
    [InlineData(2, "grant-system-admin")]
    [InlineData(2, "grant-system-admin", "a@example.com", "b@example.com")]
    [InlineData(1, "grant-system-admin", "nobody-registered-this@example.com")]
    public async Task GrantCommand_RefusesWhatItCannotDo(int exitCode, params string[] args)
    {
        SystemAdminCommand.IsRequested(args).Should().BeTrue();
        (await SystemAdminCommand.RunAsync(args, _factory.Services)).Should().Be(exitCode);
    }

    // Every request about one user by ID, with {id} for who it's about.
    private static (HttpMethod Method, string Route, object? Body)[] UserRequests() =>
    [
        (HttpMethod.Get, Routes.Users.Item, null),
        (HttpMethod.Put, Routes.Users.Item, Profile),
        (HttpMethod.Patch, Routes.Users.Item, new { firstName = "Changed" }),
        (HttpMethod.Delete, Routes.Users.Item, null),
        (HttpMethod.Post, Routes.Users.Activate, null),
    ];

    private static object NewRole() => new { Name = $"Role{Guid.NewGuid():N}", Description = "A role" };

    private static Task<HttpResponseMessage> SendAsync(TestAccount caller, HttpMethod method, string route, string id, object? body)
    {
        HttpRequestMessage request = new HttpRequestMessage(method, route.Replace("{id}", id));

        if (body is not null)
            request.Content = JsonContent.Create(body, mediaType: new(method == HttpMethod.Patch ? "application/merge-patch+json" : "application/json"));

        return caller.Client.SendAsync(request);
    }

    private static async Task<string[]> ListedAsync(TestAccount caller, string query = "limit=100&sort=-createdAt")
    {
        JsonElement page = await caller.Client.GetFromJsonAsync<JsonElement>($"{Routes.Users.Collection}?{query}");

        return page.GetProperty("data").EnumerateArray().Select(user => user.GetProperty("id").GetString()!).ToArray();
    }

    private static async Task<JsonElement> ProblemOf(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        string because = $"{response.RequestMessage!.Method} {response.RequestMessage.RequestUri} must be refused";

        response.StatusCode.Should().Be(status, because);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json", because);

        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().Should().Be(code, because);

        return problem;
    }
}
