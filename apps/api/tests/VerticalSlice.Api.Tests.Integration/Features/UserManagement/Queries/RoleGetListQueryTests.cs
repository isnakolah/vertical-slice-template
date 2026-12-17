using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Queries;

/// <summary>
/// GET /api/v1/roles: cases R1–R15 of docs/issues/roles-list-roles.md.
/// Each test signs up its own owner, whose fresh organization starts with one role, <c>SoloUser</c>, made at sign-up. Roles
/// are created by a system admin, the only one who may. Tests share one in-memory database, so a system admin's list is
/// narrowed with <c>q</c>.
/// </summary>
public class RoleGetListQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    // The route is the contract; POST already uses it, so Routes.Roles.Collection names it.
    private const string RolesPath = "/api/v1/roles";

    // The role sign-up gives every new organization.
    private const string SignUpRole = "SoloUser";

    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "R1 RoleGetListQuery: a member gets their organization's roles, sorted by name, with every field")]
    public async Task Member_GetsTheirRoles()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Editor");
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Auditor");

        HttpResponseMessage response = await owner.Client.GetAsync(RolesPath);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.TryGetProperty("nextCursor", out _).Should().BeFalse(because: "everything fits on one page");

        JsonElement[] data = body.GetProperty("data").EnumerateArray().ToArray();
        data.Select(NameOf).Should().Equal("Auditor", "Editor", SignUpRole);

        foreach (JsonElement role in data)
        {
            foreach (string field in new[] { "id", "name", "description", "createdAt", "updatedAt" })
                role.GetProperty(field).GetString().Should().NotBeNullOrEmpty(because: $"every role has {field}");

            role.GetProperty("active").ValueKind.Should().Be(JsonValueKind.True);
        }
    }

    [Fact(DisplayName = "R2 RoleGetListQuery: a member doesn't get another organization's roles")]
    public async Task Member_DoesNotGetOtherOrganizationsRoles()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);
        await CreateRoleAsync(systemAdmin, stranger.OrganizationId, "Hidden");

        (await NamesAsync(owner.Client, RolesPath)).Should().Equal(SignUpRole);
    }

    [Fact(DisplayName = "R3 RoleGetListQuery: a system admin gets roles from every organization")]
    public async Task SystemAdmin_GetsEveryOrganizationsRoles()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);
        string prefix = UniquePrefix();
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, $"{prefix}-own");
        await CreateRoleAsync(systemAdmin, stranger.OrganizationId, $"{prefix}-hidden");

        string url = $"{RolesPath}?q={prefix}";

        (await NamesAsync(systemAdmin.Client, url)).Should().Equal($"{prefix}-hidden", $"{prefix}-own");
        (await NamesAsync(owner.Client, url)).Should().Equal($"{prefix}-own");
    }

    [Fact(DisplayName = "R4 RoleGetListQuery: a new organization has only its sign-up role, and a filter that matches nothing is an empty page")]
    public async Task NewOrganization_HasOnlyItsSignUpRole()
    {
        TestAccount owner = await TestAccount.SignUpAsync(_factory);

        (await NamesAsync(owner.Client, RolesPath)).Should().Equal(SignUpRole);
        (await NamesAsync(owner.Client, $"{RolesPath}?q=nothing-starts-like-this")).Should().BeEmpty(because: "an empty page is still 200 with data: []");
    }

    [Fact(DisplayName = "R5 RoleGetListQuery: an unauthenticated request returns 401")]
    public async Task Unauthenticated_Gets401()
    {
        HttpResponseMessage response = await _factory.CreateClient().GetAsync(RolesPath);

        await ShouldBeProblem(response, HttpStatusCode.Unauthorized, "request.unauthenticated");
    }

    [Fact(DisplayName = "R6 RoleGetListQuery: active filters the roles")]
    public async Task Active_Filters()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        string retiredId = await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Retired");
        await ChangeRoleAsync(retiredId, (_, role) => role.Deactivate());

        (await NamesAsync(owner.Client, $"{RolesPath}?active=false")).Should().Equal("Retired");
        (await NamesAsync(owner.Client, $"{RolesPath}?active=true")).Should().Equal(SignUpRole);
        (await NamesAsync(owner.Client, RolesPath)).Should().Equal("Retired", SignUpRole);
    }

    [Fact(DisplayName = "R7 RoleGetListQuery: q matches the start of a name, ignoring case")]
    public async Task Q_MatchesTheStartOfTheName()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Editor");
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Engineer");
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Auditor");

        (await NamesAsync(owner.Client, $"{RolesPath}?q=e")).Should().Equal("Editor", "Engineer");
        (await NamesAsync(owner.Client, $"{RolesPath}?q=ENG")).Should().Equal("Engineer");
        (await NamesAsync(owner.Client, $"{RolesPath}?q=%20")).Should().HaveCount(4, because: "a whitespace q is treated as missing");
    }

    [Fact(DisplayName = "R8 RoleGetListQuery: q and active combine")]
    public async Task QAndActive_Combine()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Editor");
        string engineerId = await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Engineer");
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Auditor");
        await ChangeRoleAsync(engineerId, (_, role) => role.Deactivate());

        (await NamesAsync(owner.Client, $"{RolesPath}?q=E&active=true")).Should().Equal("Editor");
    }

    [Fact(DisplayName = "R9 RoleGetListQuery: sort=-name orders by name, Z to A")]
    public async Task SortByNameDescending()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Editor");
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Auditor");

        (await NamesAsync(owner.Client, $"{RolesPath}?sort=-name")).Should().Equal(SignUpRole, "Editor", "Auditor");
        (await NamesAsync(owner.Client, $"{RolesPath}?sort=name")).Should().Equal("Auditor", "Editor", SignUpRole);
    }

    [Fact(DisplayName = "R10 RoleGetListQuery: sort=createdAt and sort=-createdAt order by when the role was created")]
    public async Task SortByCreatedAt()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Charlie");
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Alpha");
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Bravo");

        (await NamesAsync(owner.Client, $"{RolesPath}?sort=createdAt")).Should().Equal(SignUpRole, "Charlie", "Alpha", "Bravo");
        (await NamesAsync(owner.Client, $"{RolesPath}?sort=-createdAt")).Should().Equal("Bravo", "Alpha", "Charlie", SignUpRole);
    }

    [Fact(DisplayName = "R11 RoleGetListQuery: following nextCursor with limit=2 returns every role exactly once")]
    public async Task Paging_ReturnsEveryRoleOnce()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();

        foreach (string name in new[] { "Delta", "Bravo", "Alpha", "Charlie" })
            await CreateRoleAsync(systemAdmin, owner.OrganizationId, name);

        List<int> pageSizes = [];
        List<string> seen = [];
        string? url = $"{RolesPath}?limit=2";

        while (url is not null)
        {
            HttpResponseMessage response = await owner.Client.GetAsync(url);
            response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
            JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();

            JsonElement[] data = body.GetProperty("data").EnumerateArray().ToArray();
            pageSizes.Add(data.Length);
            seen.AddRange(data.Select(NameOf));
            url = body.TryGetProperty("nextCursor", out JsonElement cursor)
                ? $"{RolesPath}?limit=2&cursor={Uri.EscapeDataString(cursor.GetString()!)}"
                : null;

            pageSizes.Count.Should().BeLessThan(10, because: "paging must end");
        }

        pageSizes.Should().Equal(2, 2, 1);
        seen.Should().Equal(["Alpha", "Bravo", "Charlie", "Delta", SignUpRole], because: "the default order is by name, with no repeats or gaps");
    }

    [Theory(DisplayName = "R12 RoleGetListQuery: limit below 1, or a sort field the list doesn't have, is a 400 naming it")]
    [InlineData("limit=0", "limit")]
    [InlineData("sort=description", "sort")]
    public async Task BadPagingParameters_AreInvalid(string query, string field)
    {
        TestAccount owner = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await owner.Client.GetAsync($"{RolesPath}?{query}");

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Extensions["code"]!.ToString().Should().Be("request.invalid");
        problem.Errors.Should().ContainKey(field);
    }

    [Fact(DisplayName = "R12b RoleGetListQuery: an active that isn't a boolean is a 400 malformed request")]
    public async Task ActiveThatIsNotABoolean_IsMalformed()
    {
        TestAccount owner = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await owner.Client.GetAsync($"{RolesPath}?active=maybe");

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "request.malformed");
    }

    [Fact(DisplayName = "R13 RoleGetListQuery: a cursor the server didn't issue, or one from another sort, is a 400 invalid cursor")]
    public async Task ForeignCursor_IsInvalid()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Editor");

        await ShouldBeProblem(await owner.Client.GetAsync($"{RolesPath}?cursor=garbage"), HttpStatusCode.BadRequest, "paging.invalid_cursor");

        JsonElement first = await owner.Client.GetFromJsonAsync<JsonElement>($"{RolesPath}?sort=name&limit=1");
        string cursor = first.GetProperty("nextCursor").GetString()!;

        HttpResponseMessage response = await owner.Client.GetAsync($"{RolesPath}?sort=-name&limit=1&cursor={Uri.EscapeDataString(cursor)}");

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "paging.invalid_cursor");
    }

    [Fact(DisplayName = "R14 RoleGetListQuery: a deleted role isn't returned")]
    public async Task DeletedRole_IsNotReturned()
    {
        (TestAccount owner, TestAccount systemAdmin) = await SetUpAsync();
        string goneId = await CreateRoleAsync(systemAdmin, owner.OrganizationId, "Gone");
        await ChangeRoleAsync(goneId, (dbContext, role) => dbContext.Delete(role));

        (await NamesAsync(owner.Client, RolesPath)).Should().Equal(SignUpRole);
        (await NamesAsync(owner.Client, $"{RolesPath}?active=true")).Should().Equal(SignUpRole);
    }

    [Fact(DisplayName = "R15 RoleGetListQuery: the OpenAPI document lists the operation and its error codes")]
    public void OpenApiDocument_ListsTheOperation()
    {
        OpenApiDocument document = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        document.Paths.Keys.Should().Contain(RolesPath);
        document.Paths[RolesPath].Operations!.Keys.Should().Contain(HttpMethod.Get);
        OpenApiOperation operation = document.Paths[RolesPath].Operations![HttpMethod.Get];

        operation.OperationId.Should().Be("RoleGetListQuery");

        string[] codes = operation.Responses!["400"].Content!["application/problem+json"].Schema!.Properties!["code"].Enum!
            .Select(code => code!.GetValue<string>()).ToArray();

        codes.Should().Contain(["request.invalid", "request.malformed", "paging.invalid_cursor"]);
    }

    /// <summary>An owner with a fresh organization, and a system admin to create roles in it.</summary>
    private async Task<(TestAccount Owner, TestAccount SystemAdmin)> SetUpAsync()
    {
        TestAccount owner = await TestAccount.SignUpAsync(_factory);
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        return (owner, systemAdmin);
    }

    private static async Task<string> CreateRoleAsync(TestAccount systemAdmin, string organizationId, string name)
    {
        HttpResponseMessage created = await systemAdmin.Client.PostAsJsonAsync(
            Routes.Roles.Collection,
            new { Name = name, Description = $"The {name} role.", OrganizationId = organizationId });

        created.StatusCode.Should().Be(HttpStatusCode.Created, because: await created.Content.ReadAsStringAsync());
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }

    // No endpoint deactivates or deletes a role yet, so the tests do it in the database.
    private async Task ChangeRoleAsync(string roleId, Action<IApplicationDbContext, Role> change)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        RoleId id = roleId;

        Role role = await dbContext.GetQueryable<Role>().SingleAsync(existing => existing.Id == id);
        change(dbContext, role);

        (await dbContext.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();
    }

    private static async Task<string[]> NamesAsync(HttpClient client, string url)
    {
        HttpResponseMessage response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("data").EnumerateArray().Select(NameOf).ToArray();
    }

    private static string NameOf(JsonElement role) => role.GetProperty("name").GetString()!;

    // Role names in the shared database start with it, so q finds only this test's roles.
    private static string UniquePrefix() => $"r{Guid.NewGuid():N}"[..12];

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status, because: await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().Should().Be(code);
    }
}
