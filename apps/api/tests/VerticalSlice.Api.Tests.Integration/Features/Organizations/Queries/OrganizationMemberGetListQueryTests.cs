using System.Net;
using System.Text.Json;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using VerticalSlice.Api.Features.Organizations.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Features.Organizations.Queries;

/// <summary>
/// GET /api/v1/organizations/{organizationId}/members: cases M1–M13 of docs/issues/organizations-list-members.md.
/// Each test signs up its own admin, who gets a fresh organization: tests share one in-memory database.
/// </summary>
public class OrganizationMemberGetListQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    // The route is the contract; it's the same path POST uses, so Routes.Organizations.Members already names it.
    private const string MembersPath = "/api/v1/organizations/{organizationId}/members";

    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "M1 OrganizationMemberGetListQuery: an admin gets every member, themselves and pending ones included")]
    public async Task Admin_GetsEveryMember()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        (string pendingId, _, _) = await admin.AddPendingMemberAsync();

        HttpResponseMessage response = await admin.Client.GetAsync(Members(admin.OrganizationId));

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.TryGetProperty("nextCursor", out _).Should().BeFalse(because: "everything fits on one page");

        JsonElement[] data = body.GetProperty("data").EnumerateArray().ToArray();
        data.Select(member => member.GetProperty("userId").GetString()).Should().BeEquivalentTo([admin.UserId, pendingId]);
        data.Single(member => member.GetProperty("userId").GetString() == admin.UserId).GetProperty("status").GetString().Should().Be("Active");
        data.Single(member => member.GetProperty("userId").GetString() == pendingId).GetProperty("status").GetString().Should().Be("Pending");

        foreach (JsonElement member in data)
        {
            member.GetProperty("organizationId").GetString().Should().Be(admin.OrganizationId);

            foreach (string field in new[] { "id", "firstName", "lastName", "organizationEmail", "organizationPhone", "createdAt" })
                member.GetProperty(field).GetString().Should().NotBeNullOrEmpty(because: $"every member has {field}");
        }
    }

    [Fact(DisplayName = "M2 OrganizationMemberGetListQuery: an active member who isn't an admin gets the same list")]
    public async Task Member_GetsTheSameList()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);

        string[] seenByAdmin = await UserIdsAsync(admin.Client, Members(admin.OrganizationId));
        string[] seenByMember = await UserIdsAsync(member.Client, Members(admin.OrganizationId));

        seenByMember.Should().BeEquivalentTo([admin.UserId, member.UserId]);
        seenByMember.Should().BeEquivalentTo(seenByAdmin);
    }

    [Fact(DisplayName = "M3 OrganizationMemberGetListQuery: a stranger gets 404, the same as for an organization that doesn't exist")]
    public async Task Stranger_GetsNotFound()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await stranger.Client.GetAsync(Members(admin.OrganizationId));

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "organization.not_found");
    }

    [Fact(DisplayName = "M4 OrganizationMemberGetListQuery: a system admin gets any organization's members")]
    public async Task SystemAdmin_GetsTheList()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        (await UserIdsAsync(systemAdmin.Client, Members(admin.OrganizationId))).Should().BeEquivalentTo([admin.UserId, member.UserId]);
    }

    [Fact(DisplayName = "M5 OrganizationMemberGetListQuery: an unknown organization returns a 404 problem")]
    public async Task UnknownOrganization_GetsNotFound()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await admin.Client.GetAsync(Members(FakeData.UnknownId));

        JsonElement problem = await ShouldBeProblem(response, HttpStatusCode.NotFound, "organization.not_found");
        problem.GetProperty("title").GetString().Should().Be("Organization not found");
    }

    [Fact(DisplayName = "M6 OrganizationMemberGetListQuery: an unauthenticated request returns 401")]
    public async Task Unauthenticated_Gets401()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await _factory.CreateClient().GetAsync(Members(admin.OrganizationId));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact(DisplayName = "M7 OrganizationMemberGetListQuery: status filters the members")]
    public async Task Status_Filters()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        (string pendingId, _, _) = await admin.AddPendingMemberAsync();

        (await UserIdsAsync(admin.Client, $"{Members(admin.OrganizationId)}?status=Pending")).Should().Equal(pendingId);
        (await UserIdsAsync(admin.Client, $"{Members(admin.OrganizationId)}?status=Active")).Should().Equal(admin.UserId);
        (await UserIdsAsync(admin.Client, $"{Members(admin.OrganizationId)}?status=Suspended")).Should().BeEmpty(because: "an empty page is still 200 with data: []");
    }

    [Fact(DisplayName = "M8 OrganizationMemberGetListQuery: a status that isn't one of the four returns 400 naming status")]
    public async Task UnknownStatus_IsInvalid()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await admin.Client.GetAsync($"{Members(admin.OrganizationId)}?status=Retired");

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Extensions["code"]!.ToString().Should().Be("request.invalid");
        problem.Errors.Should().ContainKey("status");
    }

    [Fact(DisplayName = "M9 OrganizationMemberGetListQuery: without sort, the oldest membership comes first")]
    public async Task DefaultSort_IsOldestFirst()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        (string first, _, _) = await admin.AddPendingMemberAsync();
        (string second, _, _) = await admin.AddPendingMemberAsync();

        (await UserIdsAsync(admin.Client, Members(admin.OrganizationId))).Should().Equal(admin.UserId, first, second);
    }

    [Fact(DisplayName = "M10 OrganizationMemberGetListQuery: sort=lastName and sort=-lastName order by last name")]
    public async Task SortByLastName()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string zed = await AddPendingMemberNamed(admin, "Zzzed");
        string abel = await AddPendingMemberNamed(admin, "Aaabel");

        string[] ascending = await UserIdsAsync(admin.Client, $"{Members(admin.OrganizationId)}?status=Pending&sort=lastName");
        string[] descending = await UserIdsAsync(admin.Client, $"{Members(admin.OrganizationId)}?status=Pending&sort=-lastName");

        ascending.Should().Equal(abel, zed);
        descending.Should().Equal(zed, abel);
    }

    [Fact(DisplayName = "M11 OrganizationMemberGetListQuery: following nextCursor with limit=2 returns every member exactly once")]
    public async Task Paging_ReturnsEveryMemberOnce()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        List<string> expected = [admin.UserId];

        for (int i = 0; i < 4; i++)
            expected.Add((await admin.AddPendingMemberAsync()).UserId);

        List<int> pageSizes = [];
        List<string> seen = [];
        string? url = $"{Members(admin.OrganizationId)}?limit=2";

        while (url is not null)
        {
            HttpResponseMessage response = await admin.Client.GetAsync(url);
            response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
            Page<OrganizationMemberViewModel> page = await response.Content.ReadPageAsync<OrganizationMemberViewModel>();

            pageSizes.Add(page.Data.Count);
            seen.AddRange(page.Data.Select(member => member.UserId));
            url = page.NextCursor is { } cursor ? $"{Members(admin.OrganizationId)}?limit=2&cursor={Uri.EscapeDataString(cursor)}" : null;

            pageSizes.Count.Should().BeLessThan(10, because: "paging must end");
        }

        pageSizes.Should().Equal(2, 2, 1);
        seen.Should().Equal(expected, because: "the default order is oldest first, with no repeats or gaps");
    }

    [Theory(DisplayName = "M12 OrganizationMemberGetListQuery: limit below 1, or a sort field the list doesn't have, is a 400 naming it")]
    [InlineData("limit=0", "limit")]
    [InlineData("sort=email", "sort")]
    public async Task BadPagingParameters_AreInvalid(string query, string field)
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await admin.Client.GetAsync($"{Members(admin.OrganizationId)}?{query}");

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Extensions["code"]!.ToString().Should().Be("request.invalid");
        problem.Errors.Should().ContainKey(field);
    }

    [Fact(DisplayName = "M13 OrganizationMemberGetListQuery: the OpenAPI document lists the operation and its error codes")]
    public void OpenApiDocument_ListsTheOperation()
    {
        OpenApiDocument document = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        document.Paths.Keys.Should().Contain(MembersPath);
        document.Paths[MembersPath].Operations!.Keys.Should().Contain(HttpMethod.Get);
        OpenApiOperation operation = document.Paths[MembersPath].Operations![HttpMethod.Get];

        operation.OperationId.Should().Be("OrganizationMemberGetListQuery");

        string[] CodesOf(string status) =>
            operation.Responses![status].Content!["application/problem+json"].Schema!.Properties!["code"].Enum!
                .Select(code => code!.GetValue<string>()).ToArray();

        CodesOf("404").Should().BeEquivalentTo("organization.not_found");
        CodesOf("400").Should().Contain(["request.invalid", "paging.invalid_cursor"]);
    }

    private static string Members(string organizationId) => MembersPath.Replace("{organizationId}", organizationId);

    private static async Task<string[]> UserIdsAsync(HttpClient client, string url)
    {
        HttpResponseMessage response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        Page<OrganizationMemberViewModel> page = await response.Content.ReadPageAsync<OrganizationMemberViewModel>();
        return page.Data.Select(member => member.UserId).ToArray();
    }

    private static async Task<string> AddPendingMemberNamed(TestAccount admin, string lastName)
    {
        var body = new
        {
            OrganizationEmail = $"member-{Guid.NewGuid():N}@example.com",
            OrganizationPhone = FakeData.UniquePhoneNumber,
            NewUser = new
            {
                FirstName = "Test",
                LastName = lastName,
                Email = $"user-{Guid.NewGuid():N}@example.com",
                Password = FakeData.FakeUserCreateRequestDTO.Generate().Password.Value,
                PhoneNumber = FakeData.UniquePhoneNumber,
            },
        };

        HttpResponseMessage added = await admin.Client.PostAsJsonAsync(Members(admin.OrganizationId), body);
        added.StatusCode.Should().Be(HttpStatusCode.Created, because: await added.Content.ReadAsStringAsync());
        return (await added.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userId").GetString()!;
    }

    private static async Task<JsonElement> ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().Should().Be(code);
        return problem;
    }
}
