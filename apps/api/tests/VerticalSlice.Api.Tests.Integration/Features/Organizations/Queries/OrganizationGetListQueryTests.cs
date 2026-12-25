using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Organizations.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Features.Organizations.Queries;

/// <summary>
/// GET /api/v1/organizations: cases G1–G11 of docs/issues/organizations-list.md.
/// Each test signs up its own admin, who gets a fresh organization: tests share one in-memory database.
/// </summary>
public class OrganizationGetListQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private const string Path = "/api/v1/organizations";

    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "G1 OrganizationGetListQuery: you get every organization you're a member of, and no others")]
    public async Task Member_GetsTheirOwn()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        await TestAccount.SignUpAsync(_factory);
        string second = await CreateAsync(admin, "Second");

        (await IdsAsync(admin)).Should().BeEquivalentTo([admin.OrganizationId, second]);
    }

    [Fact(DisplayName = "G2 OrganizationGetListQuery: a member who isn't an admin gets the organization too")]
    public async Task PlainMember_GetsIt()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);

        (await IdsAsync(member)).Should().Contain(admin.OrganizationId);
    }

    [Fact(DisplayName = "G3 OrganizationGetListQuery: a suspended organization is left out for its members, and listed for a system admin")]
    public async Task Suspended_IsLeftOutForMembers()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string name = $"Suspended {Guid.NewGuid():N}";
        string suspended = await CreateAsync(admin, name);
        (await systemAdmin.Client.PostAsync($"{Path}/{suspended}/suspend", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await IdsAsync(admin)).Should().Equal(admin.OrganizationId);
        (await IdsAsync(systemAdmin, $"?status=Suspended&q={Uri.EscapeDataString(name)}")).Should().Equal(suspended);
    }

    [Fact(DisplayName = "G4 OrganizationGetListQuery: status filters the organizations")]
    public async Task Status_Filters()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string inactive = await CreateAsync(admin, "Resting", status: "Inactive");

        (await IdsAsync(admin, "?status=Inactive")).Should().Equal(inactive);
        (await IdsAsync(admin, "?status=Active")).Should().Equal(admin.OrganizationId);
    }

    [Theory(DisplayName = "G5 OrganizationGetListQuery: a status that isn't one of the names is a 400 naming status")]
    [InlineData("Retired")]
    [InlineData("1")]
    public async Task UnknownStatus_IsInvalid(string status) => await ShouldBeInvalidAsync($"?status={status}", "status");

    [Fact(DisplayName = "G6 OrganizationGetListQuery: q matches any part of the name, ignoring case and the space around it")]
    public async Task Q_MatchesAnyPartOfTheName()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string workshop = await CreateAsync(admin, "Zebra Workshop");
        string zebra = await CreateAsync(admin, "The Zebra");
        await CreateAsync(admin, "Garden Club");

        (await IdsAsync(admin, "?q=zEBRA")).Should().Equal(zebra, workshop);
        (await IdsAsync(admin, "?q=%20zebra%20")).Should().Equal(zebra, workshop);
    }

    [Fact(DisplayName = "G7 OrganizationGetListQuery: sorts by name, unless it's asked for another order")]
    public async Task Sort_Orders()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string b = await CreateAsync(admin, "Zoo B");
        string a = await CreateAsync(admin, "Zoo A");

        (await IdsAsync(admin, "?q=zoo")).Should().Equal(a, b);
        (await IdsAsync(admin, "?q=zoo&sort=-name")).Should().Equal(b, a);
        (await IdsAsync(admin, "?q=zoo&sort=createdAt")).Should().Equal(b, a);
        (await IdsAsync(admin, "?q=zoo&sort=-createdAt")).Should().Equal(a, b);
    }

    [Fact(DisplayName = "G8 OrganizationGetListQuery: following nextCursor returns every organization once")]
    public async Task Paging_ReturnsEachOnce()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string[] expected = [await CreateAsync(admin, "Zoo A"), await CreateAsync(admin, "Zoo B"), await CreateAsync(admin, "Zoo C")];

        Page<OrganizationViewModel> first = await PageAsync(admin, "?q=zoo&limit=2");
        first.NextCursor.Should().NotBeNull();
        Page<OrganizationViewModel> second = await PageAsync(admin, $"?q=zoo&limit=2&cursor={Uri.EscapeDataString(first.NextCursor!)}");

        first.Data.Should().HaveCount(2);
        first.Data.Concat(second.Data).Select(organization => organization.Id).Should().Equal(expected);
        second.NextCursor.Should().BeNull();
    }

    [Fact(DisplayName = "G9 OrganizationGetListQuery: a cursor the server didn't issue is a 400")]
    public async Task MadeUpCursor_IsInvalid()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await admin.Client.GetAsync($"{Path}?cursor=made-up");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("paging.invalid_cursor");
    }

    [Theory(DisplayName = "G10 OrganizationGetListQuery: a limit below 1, or a sort the list doesn't have, is a 400 naming it")]
    [InlineData("?limit=0", "limit")]
    [InlineData("?sort=slug", "sort")]
    public async Task BadPaging_IsInvalid(string query, string field) => await ShouldBeInvalidAsync(query, field);

    [Fact(DisplayName = "G11 OrganizationGetListQuery: an unauthenticated request is a 401")]
    public async Task Unauthenticated_Gets401() =>
        (await _factory.CreateClient().GetAsync(Path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    private static async Task<string> CreateAsync(TestAccount account, string name, string status = "Active")
    {
        HttpResponseMessage response = await account.Client.PostAsJsonAsync(
            Path,
            new { Name = name, Slug = $"org-{Guid.NewGuid():N}", Status = status, Addresses = FakeData.FakeOrganizationAddresses() });
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task<Page<OrganizationViewModel>> PageAsync(TestAccount account, string query)
    {
        HttpResponseMessage response = await account.Client.GetAsync($"{Path}{query}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        return await response.Content.ReadPageAsync<OrganizationViewModel>();
    }

    private static async Task<string[]> IdsAsync(TestAccount account, string query = "") =>
        [.. (await PageAsync(account, query)).Data.Select(organization => organization.Id)];

    private async Task ShouldBeInvalidAsync(string query, string field)
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await admin.Client.GetAsync($"{Path}{query}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        problem.Extensions["code"]!.ToString().Should().Be("request.invalid");
        problem.Errors.Should().ContainKey(field);
    }
}
