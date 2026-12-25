using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Todos.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.Organizations.Commands;

/// <summary>
/// POST /api/v1/organizations/{id}/suspend and .../activate: cases O1–O19 of docs/issues/organizations-suspend.md. While
/// an organization is suspended its members are treated as if they weren't members; a system admin still sees it.
/// Each test signs up its own admin, who gets a fresh organization: tests share one database.
/// </summary>
public class OrganizationStatusCommandsTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "O1 OrganizationSuspendCommand: a system admin suspends an active organization, which reads back as suspended")]
    public async Task Suspend_ReturnsTheSuspendedOrganization()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await systemAdmin.Client.PostAsync(Suspend(admin.OrganizationId), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        response.Headers.ETag.Should().NotBeNull(because: "the organization is versioned");
        JsonElement organization = await response.Content.ReadFromJsonAsync<JsonElement>();
        organization.GetProperty("id").GetString().Should().Be(admin.OrganizationId);
        organization.GetProperty("status").GetString().Should().Be("Suspended");
        (await StatusAsync(systemAdmin, admin.OrganizationId)).Should().Be("Suspended");
    }

    [Fact(DisplayName = "O2 OrganizationSuspendCommand: suspending it again returns 200 with it, and saves nothing")]
    public async Task SuspendAgain_ReturnsItUnchanged()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage first = await systemAdmin.Client.PostAsync(Suspend(admin.OrganizationId), null);
        HttpResponseMessage again = await systemAdmin.Client.PostAsync(Suspend(admin.OrganizationId), null);

        first.StatusCode.Should().Be(HttpStatusCode.OK, because: await first.Content.ReadAsStringAsync());
        again.StatusCode.Should().Be(HttpStatusCode.OK, because: await again.Content.ReadAsStringAsync());
        (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Suspended");
        again.ETag.Should().Be(first.ETag, because: "a retry saves nothing, so the version doesn't move");
    }

    [Fact(DisplayName = "O3 OrganizationSuspendCommand: its admin opening a suspended organization gets 404 organization.not_found")]
    public async Task Suspended_AdminCantOpenIt()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        (await admin.Client.GetAsync(Organization(admin.OrganizationId))).StatusCode.Should().Be(HttpStatusCode.OK);

        await SuspendAsync(systemAdmin, admin.OrganizationId);

        await ShouldBeProblem(await admin.Client.GetAsync(Organization(admin.OrganizationId)), HttpStatusCode.NotFound, "organization.not_found");
    }

    [Fact(DisplayName = "O4 OrganizationSuspendCommand: its admin listing a suspended organization's members gets 404 organization.not_found")]
    public async Task Suspended_AdminCantListItsMembers()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        await SuspendAsync(systemAdmin, admin.OrganizationId);

        await ShouldBeProblem(await admin.Client.GetAsync(Members(admin.OrganizationId)), HttpStatusCode.NotFound, "organization.not_found");
    }

    [Fact(DisplayName = "O5 OrganizationSuspendCommand: a suspended organization's todo is a 404 todo.not_found to its admin, and left out of the list")]
    public async Task Suspended_TodosAreHidden()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string todoId = await CreateTodoAsync(admin);

        await SuspendAsync(systemAdmin, admin.OrganizationId);

        await ShouldBeProblem(await admin.Client.GetAsync(Todo(todoId)), HttpStatusCode.NotFound, "todo.not_found");
        (await TodoIdsAsync(admin)).Should().NotContain(todoId);
    }

    [Fact(DisplayName = "O6 OrganizationSuspendCommand: a member loses the organization and its todos at once, on the token they already had")]
    public async Task Suspended_MemberLosesAccessAtOnce()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        string todoId = await CreateTodoAsync(admin);
        (await member.Client.GetAsync(Todo(todoId))).StatusCode.Should().Be(HttpStatusCode.OK, because: "a member sees its todos before");

        await SuspendAsync(systemAdmin, admin.OrganizationId);

        await ShouldBeProblem(await member.Client.GetAsync(Organization(admin.OrganizationId)), HttpStatusCode.NotFound, "organization.not_found");
        await ShouldBeProblem(await member.Client.GetAsync(Todo(todoId)), HttpStatusCode.NotFound, "todo.not_found");
    }

    [Fact(DisplayName = "O7 OrganizationSuspendCommand: a suspended organization's admin can still sign in and read their own account")]
    public async Task Suspended_AdminCanStillSignIn()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        await SuspendAsync(systemAdmin, admin.OrganizationId);

        HttpClient client = _factory.CreateClient();
        client.SetBearerToken(await client.LoginAsync(admin.Email, admin.Password));
        HttpResponseMessage me = await client.GetAsync(Routes.Users.Current);

        me.StatusCode.Should().Be(HttpStatusCode.OK, because: await me.Content.ReadAsStringAsync());
        (await me.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString().Should().Be(admin.UserId);
    }

    [Fact(DisplayName = "O8 OrganizationSuspendCommand: a member keeps their other organization, and a new token names it")]
    public async Task Suspended_OtherOrganizationStays_AndTheTokenNamesIt()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string secondOrganizationId = await admin.Client.CreateOrganization();

        await SuspendAsync(systemAdmin, admin.OrganizationId);

        await ShouldBeProblem(await admin.Client.GetAsync(Organization(admin.OrganizationId)), HttpStatusCode.NotFound, "organization.not_found");
        (await admin.Client.GetAsync(Organization(secondOrganizationId))).StatusCode.Should().Be(HttpStatusCode.OK);
        string token = await _factory.CreateClient().LoginAsync(admin.Email, admin.Password);
        OrganizationClaimOf(token).Should().Be(secondOrganizationId, because: "a token names an organization its user can use");
    }

    [Fact(DisplayName = "O9 OrganizationSuspendCommand: another organization's admin is unaffected")]
    public async Task Suspended_OtherOrganizationsAreUnaffected()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount otherAdmin = await TestAccount.SignUpAsync(_factory);
        string otherTodoId = await CreateTodoAsync(otherAdmin);

        await SuspendAsync(systemAdmin, admin.OrganizationId);

        (await otherAdmin.Client.GetAsync(Organization(otherAdmin.OrganizationId))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await otherAdmin.Client.GetAsync(Todo(otherTodoId))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "O10 OrganizationSuspendCommand: a system admin still opens a suspended organization and lists its members")]
    public async Task Suspended_SystemAdminStillSeesIt()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        await SuspendAsync(systemAdmin, admin.OrganizationId);

        HttpResponseMessage organization = await systemAdmin.Client.GetAsync(Organization(admin.OrganizationId));
        HttpResponseMessage members = await systemAdmin.Client.GetAsync(Members(admin.OrganizationId));

        organization.StatusCode.Should().Be(HttpStatusCode.OK, because: await organization.Content.ReadAsStringAsync());
        (await organization.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Suspended");
        members.StatusCode.Should().Be(HttpStatusCode.OK, because: await members.Content.ReadAsStringAsync());
    }

    [Fact(DisplayName = "O11 OrganizationActivateCommand: reactivating gives its admin and members back the organization, its members and its todos")]
    public async Task Activate_GivesEverythingBack()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        string todoId = await CreateTodoAsync(admin);
        await SuspendAsync(systemAdmin, admin.OrganizationId);

        HttpResponseMessage response = await systemAdmin.Client.PostAsync(Activate(admin.OrganizationId), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Active");
        (await admin.Client.GetAsync(Organization(admin.OrganizationId))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await MemberUserIdsAsync(admin)).Should().BeEquivalentTo([admin.UserId, member.UserId], because: "a suspension removes nobody");
        (await member.Client.GetAsync(Todo(todoId))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await TodoIdsAsync(admin)).Should().Contain(todoId);
    }

    [Fact(DisplayName = "O12 OrganizationActivateCommand: activating an active organization returns 200 with it, and saves nothing")]
    public async Task ActivateActive_ReturnsItUnchanged()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        HttpResponseMessage before = await systemAdmin.Client.GetAsync(Organization(admin.OrganizationId));

        HttpResponseMessage response = await systemAdmin.Client.PostAsync(Activate(admin.OrganizationId), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Active");
        response.ETag.Should().Be(before.ETag, because: "nothing was saved, so the version doesn't move");
    }

    [Fact(DisplayName = "O13 OrganizationActivateCommand: an inactive organization still answers its admin, and activating makes it active")]
    public async Task Inactive_StillAnswers_AndActivates()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string inactiveId = await CreateOrganizationAsync(admin, status: "Inactive");

        HttpResponseMessage opened = await admin.Client.GetAsync(Organization(inactiveId));
        HttpResponseMessage response = await systemAdmin.Client.PostAsync(Activate(inactiveId), null);

        opened.StatusCode.Should().Be(HttpStatusCode.OK, because: "only a suspension blocks members; Inactive is out of scope");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Active");
    }

    [Fact(DisplayName = "O14 OrganizationSuspendCommand: suspending an inactive organization makes it suspended")]
    public async Task SuspendInactive_MakesItSuspended()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string inactiveId = await CreateOrganizationAsync(admin, status: "Inactive");

        HttpResponseMessage response = await systemAdmin.Client.PostAsync(Suspend(inactiveId), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Suspended");
        await ShouldBeProblem(await admin.Client.GetAsync(Organization(inactiveId)), HttpStatusCode.NotFound, "organization.not_found");
    }

    [Fact(DisplayName = "O15 OrganizationSuspendCommand: the organization's own admin gets 403 request.forbidden, and it stays active")]
    public async Task Suspend_ByItsAdmin_IsForbidden()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await admin.Client.PostAsync(Suspend(admin.OrganizationId), null);

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "request.forbidden");
        (await StatusAsync(systemAdmin, admin.OrganizationId)).Should().Be("Active");
    }

    [Fact(DisplayName = "O16 OrganizationActivateCommand: a suspended organization's admin gets 403 request.forbidden, and it stays suspended")]
    public async Task Activate_ByItsAdmin_IsForbidden()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        await SuspendAsync(systemAdmin, admin.OrganizationId);

        HttpResponseMessage response = await admin.Client.PostAsync(Activate(admin.OrganizationId), null);

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "request.forbidden");
        (await StatusAsync(systemAdmin, admin.OrganizationId)).Should().Be("Suspended");
    }

    [Theory(DisplayName = "O17 Organization status: an unknown organization returns 404 organization.not_found")]
    [InlineData("suspend")]
    [InlineData("activate")]
    public async Task UnknownOrganization_IsNotFound(string action)
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        HttpResponseMessage response = await systemAdmin.Client.PostAsync(Route(action, FakeData.UnknownId), null);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "organization.not_found");
    }

    [Theory(DisplayName = "O18 Organization status: an id that isn't an ID returns 400 request.malformed")]
    [InlineData("suspend")]
    [InlineData("activate")]
    public async Task MalformedId_IsMalformed(string action)
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        HttpResponseMessage response = await systemAdmin.Client.PostAsync(Route(action, "not-an-id"), null);

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "request.malformed");
    }

    [Theory(DisplayName = "O19 Organization status: signed out, it returns 401 and nothing changes")]
    [InlineData("suspend")]
    [InlineData("activate")]
    public async Task SignedOut_Gets401(string action)
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await _factory.CreateClient().PostAsync(Route(action, admin.OrganizationId), null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await StatusAsync(systemAdmin, admin.OrganizationId)).Should().Be("Active");
    }

    private static string Route(string action, string organizationId) =>
        (action == "suspend" ? Routes.Organizations.Suspend : Routes.Organizations.Activate).Replace("{id}", organizationId);

    private static string Suspend(string organizationId) => Route("suspend", organizationId);

    private static string Activate(string organizationId) => Route("activate", organizationId);

    private static string Organization(string organizationId) => Routes.Organizations.Item.Replace("{id}", organizationId);

    private static string Members(string organizationId) => Routes.Organizations.Members.Replace("{organizationId}", organizationId);

    private static string Todo(string todoId) => Routes.Todos.Item.Replace("{id}", todoId);

    private static async Task SuspendAsync(TestAccount systemAdmin, string organizationId)
    {
        HttpResponseMessage response = await systemAdmin.Client.PostAsync(Suspend(organizationId), null);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
    }

    /// <summary>The organization's status, as a system admin reads it.</summary>
    private static async Task<string> StatusAsync(TestAccount systemAdmin, string organizationId)
    {
        HttpResponseMessage response = await systemAdmin.Client.GetAsync(Organization(organizationId));
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString()!;
    }

    /// <summary>Creates an organization with <paramref name="status"/>, whose admin is <paramref name="admin"/>.</summary>
    private static async Task<string> CreateOrganizationAsync(TestAccount admin, string status)
    {
        HttpResponseMessage response = await admin.Client.PostAsJsonAsync(
            Routes.Organizations.Collection,
            new { Name = "Test Organization", Slug = $"test-org-{Guid.NewGuid():N}", Status = status, Addresses = FakeData.FakeOrganizationAddresses() });
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync());

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }

    /// <summary>Creates a todo in <paramref name="admin"/>'s organization and returns its ID.</summary>
    private static async Task<string> CreateTodoAsync(TestAccount admin)
    {
        HttpResponseMessage created = await admin.Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = "Before the suspension" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, because: await created.Content.ReadAsStringAsync());

        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task<string[]> TodoIdsAsync(TestAccount caller)
    {
        HttpResponseMessage response = await caller.Client.GetAsync($"{Routes.Todos.Collection}?limit=100");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        JsonElement page = await response.Content.ReadFromJsonAsync<JsonElement>();

        return [.. page.GetProperty("data").EnumerateArray().Select(todo => todo.GetProperty("id").GetString()!)];
    }

    private static async Task<string[]> MemberUserIdsAsync(TestAccount admin)
    {
        HttpResponseMessage response = await admin.Client.GetAsync($"{Members(admin.OrganizationId)}?limit=100");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        JsonElement page = await response.Content.ReadFromJsonAsync<JsonElement>();

        return [.. page.GetProperty("data").EnumerateArray().Select(member => member.GetProperty("userId").GetString()!)];
    }

    private static string OrganizationClaimOf(string token) =>
        new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.Single(claim => claim.Type == "organizationId").Value;

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status, because: await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be(code);
    }
}
