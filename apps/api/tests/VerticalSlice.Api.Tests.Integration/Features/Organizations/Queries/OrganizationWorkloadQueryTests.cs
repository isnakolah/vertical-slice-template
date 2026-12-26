using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Tests.Integration.Features.Organizations.Queries;

/// <summary>
/// GET /api/v1/organizations/{organizationId}/workload: cases W1–W13 of docs/issues/organizations-workload.md.
/// Each test signs up its own admin, who gets a fresh organization: tests share one in-memory database.
/// </summary>
public class OrganizationWorkloadQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact(DisplayName = "W1 OrganizationWorkloadQuery: counts a member's open, overdue and completed todos")]
    public async Task Counts_EachKind()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        await AddTodoAsync(admin);
        await AddTodoAsync(admin, due: Today.AddDays(3));
        await AddTodoAsync(admin, due: Today.AddDays(-2));
        await CompleteAsync(admin, await AddTodoAsync(admin, due: Today.AddDays(-5)));

        MemberWorkload only = (await WorkloadAsync(admin, admin.OrganizationId)).Should().ContainSingle().Subject;

        only.UserId.Should().Be(admin.UserId);
        (only.OpenCount, only.OverdueCount, only.CompletedCount).Should().Be((3, 1, 1));
        only.NextDueDate.Should().Be(Today.AddDays(-2), because: "a completed todo's due date doesn't count");
    }

    [Fact(DisplayName = "W2 OrganizationWorkloadQuery: a member with no todos is listed with zeros, and their name")]
    public async Task NoTodos_IsListedWithZeros()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        JsonElement me = await member.Client.GetFromJsonAsync<JsonElement>(Routes.Users.Current);

        MemberWorkload idle = (await WorkloadAsync(admin, admin.OrganizationId)).Single(item => item.UserId == member.UserId);

        (idle.OpenCount, idle.OverdueCount, idle.CompletedCount, idle.NextDueDate).Should().Be((0, 0, 0, (DateOnly?)null));
        idle.FirstName.Should().Be(me.GetProperty("firstName").GetString());
        idle.LastName.Should().Be(me.GetProperty("lastName").GetString());
    }

    [Fact(DisplayName = "W3 OrganizationWorkloadQuery: a todo due today isn't overdue")]
    public async Task DueToday_IsNotOverdue()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        await AddTodoAsync(admin, due: Today);

        MemberWorkload only = (await WorkloadAsync(admin, admin.OrganizationId)).Single();

        (only.OpenCount, only.OverdueCount).Should().Be((1, 0));
    }

    [Fact(DisplayName = "W4 OrganizationWorkloadQuery: days sets how far back completed todos count, 7 by default")]
    public async Task Days_SetsThePeriod()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        await CompleteAsync(admin, await AddTodoAsync(admin));
        await CompleteAsync(admin, await AddTodoAsync(admin), daysAgo: 10);

        (await WorkloadAsync(admin, admin.OrganizationId)).Single().CompletedCount.Should().Be(1);
        (await WorkloadAsync(admin, admin.OrganizationId, "?days=30")).Single().CompletedCount.Should().Be(2);
    }

    [Fact(DisplayName = "W5 OrganizationWorkloadQuery: the most overdue come first, then the most open")]
    public async Task Order_IsOverdueThenOpen()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount late = await admin.AddMemberAsync(_factory);
        TestAccount busy = await admin.AddMemberAsync(_factory);
        TestAccount idle = await admin.AddMemberAsync(_factory);
        await AddTodoAsync(admin);
        await AddTodoAsync(late, due: Today.AddDays(-1));
        await AddTodoAsync(busy);
        await AddTodoAsync(busy);

        (await WorkloadAsync(admin, admin.OrganizationId)).Select(item => item.UserId)
            .Should().Equal(late.UserId, busy.UserId, admin.UserId, idle.UserId);
    }

    [Fact(DisplayName = "W6 OrganizationWorkloadQuery: members with the same counts are in order of last name")]
    public async Task Ties_AreByLastName()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        await admin.AddMemberAsync(_factory);
        await admin.AddMemberAsync(_factory);
        await admin.AddMemberAsync(_factory);

        MemberWorkload[] all = await WorkloadAsync(admin, admin.OrganizationId);

        all.Should().HaveCount(4);
        all.Select(item => item.LastName).Should().BeInAscendingOrder(StringComparer.InvariantCulture);
    }

    [Fact(DisplayName = "W7 OrganizationWorkloadQuery: overdueOnly leaves out everyone with nothing overdue")]
    public async Task OverdueOnly_Filters()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount late = await admin.AddMemberAsync(_factory);
        await AddTodoAsync(admin);
        await AddTodoAsync(late, due: Today.AddDays(-1));

        (await WorkloadAsync(admin, admin.OrganizationId, "?overdueOnly=true")).Select(item => item.UserId).Should().Equal(late.UserId);
    }

    [Fact(DisplayName = "W8 OrganizationWorkloadQuery: a pending member and a deleted todo don't count")]
    public async Task PendingAndDeleted_AreLeftOut()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        await admin.AddPendingMemberAsync();
        string todo = await AddTodoAsync(admin);
        (await admin.Client.DeleteAsync($"/api/v1/todos/{todo}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        MemberWorkload only = (await WorkloadAsync(admin, admin.OrganizationId)).Should().ContainSingle().Subject;

        only.UserId.Should().Be(admin.UserId);
        only.OpenCount.Should().Be(0);
    }

    [Fact(DisplayName = "W9 OrganizationWorkloadQuery: only todos in this organization count")]
    public async Task OtherOrganizationsTodos_DoNotCount()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        await AddTodoAsync(admin);
        string second = await CreateOrganizationAsync(admin);

        (await WorkloadAsync(admin, second)).Should().ContainSingle().Which.OpenCount.Should().Be(0);
    }

    [Fact(DisplayName = "W10 OrganizationWorkloadQuery: a system admin sees the same numbers for an organization they aren't in")]
    public async Task SystemAdmin_SeesTheSame()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        await AddTodoAsync(admin, due: Today.AddDays(-1));

        MemberWorkload[] seen = await WorkloadAsync(systemAdmin, admin.OrganizationId);

        seen.Should().ContainSingle().Which.OverdueCount.Should().Be(1);
        seen.Should().Equal(await WorkloadAsync(admin, admin.OrganizationId));
    }

    [Fact(DisplayName = "W11 OrganizationWorkloadQuery: a member who isn't an admin gets a 403, and a stranger a 404")]
    public async Task OnlyAdmins_SeeIt()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);

        await ShouldBeProblemAsync(await GetAsync(member, admin.OrganizationId), HttpStatusCode.Forbidden, "request.forbidden");
        await ShouldBeProblemAsync(await GetAsync(stranger, admin.OrganizationId), HttpStatusCode.NotFound, "organization.not_found");
    }

    [Theory(DisplayName = "W12 OrganizationWorkloadQuery: days outside 1 to 90 is a 400 naming it")]
    [InlineData(0)]
    [InlineData(91)]
    public async Task BadDays_IsInvalid(int days)
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await GetAsync(admin, admin.OrganizationId, $"?days={days}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadValidationProblemAsync()).Errors.Should().ContainKey("days");
    }

    [Fact(DisplayName = "W13 OrganizationWorkloadQuery: an unauthenticated request is a 401")]
    public async Task Unauthenticated_Gets401() =>
        (await _factory.CreateClient().GetAsync(PathOf(FakeData.UnknownId))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

    private static string PathOf(string organizationId) => $"/{Routes.Organizations.Workload.Replace("{organizationId}", organizationId)}";

    private static Task<HttpResponseMessage> GetAsync(TestAccount caller, string organizationId, string query = "") =>
        caller.Client.GetAsync($"{PathOf(organizationId)}{query}");

    private static async Task<MemberWorkload[]> WorkloadAsync(TestAccount caller, string organizationId, string query = "")
    {
        HttpResponseMessage response = await GetAsync(caller, organizationId, query);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());

        return [.. (await response.Content.ReadPageAsync<MemberWorkload>()).Data];
    }

    private static async Task<string> AddTodoAsync(TestAccount account, DateOnly? due = null)
    {
        string id = await CreatedIdAsync(await account.Client.PostAsJsonAsync("/api/v1/todos", new { Title = "Something to do" }));

        if (due is not null)
            (await account.Client.PutAsJsonAsync($"/api/v1/todos/{id}/due-date", new { DueDate = due })).StatusCode.Should().Be(HttpStatusCode.OK);

        return id;
    }

    // Completes it now, or, in the database, some days ago: the API always completes a todo at the time it's asked.
    private async Task CompleteAsync(TestAccount account, string todo, int daysAgo = 0)
    {
        (await account.Client.PostAsync($"/api/v1/todos/{todo}/complete", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        if (daysAgo == 0)
            return;

        using IServiceScope scope = _factory.Services.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        TodoId id = TodoId.Parse(todo, null);
        Todo saved = await db.Set<Todo>().IgnoreQueryFilters().SingleAsync(existing => existing.Id == id);
        saved.Reopen();
        saved.Complete(DateTime.UtcNow.AddDays(-daysAgo));
        await db.SaveChangesAsync();
    }

    private static async Task<string> CreateOrganizationAsync(TestAccount account) =>
        await CreatedIdAsync(await account.Client.PostAsJsonAsync(
            $"/{Routes.Organizations.Collection}",
            new { Name = "Second", Slug = $"org-{Guid.NewGuid():N}", Status = "Active", Addresses = FakeData.FakeOrganizationAddresses() }));

    private static async Task<string> CreatedIdAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status, because: await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be(code);
    }
}
