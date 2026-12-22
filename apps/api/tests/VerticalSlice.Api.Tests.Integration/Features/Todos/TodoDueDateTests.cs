using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.ViewModels;
using VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

namespace VerticalSlice.Api.Tests.Integration.Features.Todos;

/// <summary>
/// PUT /api/v1/todos/{id}/due-date and GET /api/v1/todos?overdue=: the cases of docs/issues/todos-due-dates.md.
/// </summary>
public class TodoDueDateTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private const string DueDatePath = "/api/v1/todos/{id}/due-date";

    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "D1 D2 TodoSetDueDateCommand: a date is set, saved and replaced, each time with a new ETag")]
    public async Task Date_IsSetAndReplaced()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client);

        HttpResponseMessage first = await SetDueDate(Client, todo.Id, "2026-12-24");
        await ShouldBeDue(first, "2026-12-24");
        HttpResponseMessage fetched = await Client.GetAsync(Item(todo.Id));
        await ShouldBeDue(fetched, "2026-12-24");
        fetched.ETag.Should().Be(first.ETag);

        HttpResponseMessage second = await SetDueDate(Client, todo.Id, "2026-12-31");
        await ShouldBeDue(second, "2026-12-31");
        second.ETag.Should().NotBe(first.ETag, because: "the date changed");
    }

    [Fact(DisplayName = "D3 TodoSetDueDateCommand: null clears the date")]
    public async Task Null_ClearsTheDate()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client);
        HttpResponseMessage set = await SetDueDate(Client, todo.Id, "2026-12-24");

        HttpResponseMessage cleared = await SetDueDate(Client, todo.Id, null);

        await ShouldBeDue(cleared, null);
        cleared.ETag.Should().NotBe(set.ETag);
        await ShouldBeDue(await Client.GetAsync(Item(todo.Id)), null);
    }

    [Theory(DisplayName = "D4 D5 TodoSetDueDateCommand: setting what's already there changes nothing")]
    [InlineData("2026-12-24")]
    [InlineData(null)]
    public async Task SameDate_ChangesNothing(string? dueDate)
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client);
        HttpResponseMessage before = dueDate is null ? await Client.GetAsync(Item(todo.Id)) : await SetDueDate(Client, todo.Id, dueDate);

        HttpResponseMessage again = await SetDueDate(Client, todo.Id, dueDate);

        again.StatusCode.Should().Be(HttpStatusCode.OK);
        again.ETag.Should().Be(before.ETag, because: "nothing was saved");
        (await again.Content.ReadAsStringAsync()).Should().Be(await before.Content.ReadAsStringAsync());
    }

    [Fact(DisplayName = "D6 TodoSetDueDateCommand: a past date is accepted")]
    public async Task PastDate_IsAccepted()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client);

        await ShouldBeDue(await SetDueDate(Client, todo.Id, "2020-01-01"), "2020-01-01");
    }

    [Theory(DisplayName = "D7 D8 TodoSetDueDateCommand: a body with no date, or one that isn't a date, is a 400 and changes nothing")]
    [InlineData("{}")]
    [InlineData("""{ "dueDate": "2026-02-30" }""")]
    [InlineData("""{ "dueDate": "24/12/2026" }""")]
    [InlineData("""{ "dueDate": "2026-12-24T10:00:00Z" }""")]
    public async Task UnreadableBody_IsMalformed(string body)
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client);
        await SetDueDate(Client, todo.Id, "2026-12-24");

        HttpResponseMessage response = await Client.PutAsync(DueDate(todo.Id), new StringContent(body, Encoding.UTF8, "application/json"));

        await ShouldFail(response, HttpStatusCode.BadRequest, "request.malformed");
        await ShouldBeDue(await Client.GetAsync(Item(todo.Id)), "2026-12-24");
    }

    [Fact(DisplayName = "D9 D10 TodoSetDueDateCommand: completing, reopening, replacing and patching a todo keep its due date")]
    public async Task OtherChanges_KeepTheDate()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client);
        await SetDueDate(Client, todo.Id, "2026-12-24");

        await ShouldBeDue(await Client.PostAsync(Routes.Todos.Complete.Replace("{id}", todo.Id), null), "2026-12-24");
        await ShouldBeDue(await Client.PostAsync(Routes.Todos.Reopen.Replace("{id}", todo.Id), null), "2026-12-24");
        await ShouldBeDue(await Client.PutAsJsonAsync(Item(todo.Id), new TodoCreateDTO { Title = "Renamed" }), "2026-12-24");
        await ShouldBeDue(
            await Client.PatchAsync(Item(todo.Id), new StringContent("""{ "notes": "More" }""", Encoding.UTF8, "application/merge-patch+json")),
            "2026-12-24");
    }

    [Fact(DisplayName = "D11 TodoSetDueDateCommand: an old ETag in If-Match is a 412 and changes nothing")]
    public async Task StaleETag_IsRefused()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client);
        string old = (await Client.GetAsync(Item(todo.Id))).Headers.GetValues("ETag").Single();
        await SetDueDate(Client, todo.Id, "2026-12-24");

        using HttpRequestMessage request = new(HttpMethod.Put, DueDate(todo.Id)) { Content = JsonContent.Create(new { dueDate = "2026-12-31" }) };
        request.Headers.TryAddWithoutValidation("If-Match", old);
        HttpResponseMessage response = await Client.SendAsync(request);

        await ShouldFail(response, HttpStatusCode.PreconditionFailed, "request.precondition_failed");
        await ShouldBeDue(await Client.GetAsync(Item(todo.Id)), "2026-12-24");
    }

    [Fact(DisplayName = "D12 TodoSetDueDateCommand: an unknown or deleted todo is a 404")]
    public async Task MissingTodo_IsNotFound()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client);
        (await Client.DeleteAsync(Item(todo.Id))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await ShouldFail(await SetDueDate(Client, FakeData.UnknownId, "2026-12-24"), HttpStatusCode.NotFound, "todo.not_found");
        await ShouldFail(await SetDueDate(Client, todo.Id, "2026-12-24"), HttpStatusCode.NotFound, "todo.not_found");
    }

    [Fact(DisplayName = "D13 TodoSetDueDateCommand: another organization's todo is a 404 and doesn't change")]
    public async Task OtherOrganizationsTodo_IsNotFound()
    {
        await SignIn(Client);
        TodoViewModel mine = await CreateTodo(Client);
        await SetDueDate(Client, mine.Id, "2026-12-24");
        HttpClient outsider = _factory.CreateClient();
        await SignIn(outsider);

        await ShouldFail(await SetDueDate(outsider, mine.Id, "2020-01-01"), HttpStatusCode.NotFound, "todo.not_found");

        await ShouldBeDue(await Client.GetAsync(Item(mine.Id)), "2026-12-24");
    }

    [Fact(DisplayName = "D14 TodoSetDueDateCommand: an unauthenticated request is a 401")]
    public async Task Unauthenticated_Returns401() =>
        await ShouldFail(await SetDueDate(_factory.CreateClient(), FakeData.UnknownId, "2026-12-24"), HttpStatusCode.Unauthorized, "request.unauthenticated");

    [Fact(DisplayName = "D15 TodoSetDueDateCommand: with its feature off, it's a 403")]
    public async Task FeatureOff_IsForbidden()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        TodoViewModel todo = await CreateTodo(Client);
        FeatureId feature = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureKeys.Todos.SetDueDate);
        string toggle = $"/api/v1/features/{feature}/users/{admin.UserId}";
        (await Client.PutAsJsonAsync(toggle, new { Enabled = false })).StatusCode.Should().Be(HttpStatusCode.OK);

        await ShouldFail(await SetDueDate(Client, todo.Id, "2026-12-24"), HttpStatusCode.Forbidden, "feature.disabled");
    }

    [Fact(DisplayName = "L1 L2 L3 L4 L5 TodoGetListQuery: overdue lists open todos due before today, or all the others")]
    public async Task Overdue_FiltersTheList()
    {
        await using WebApplicationFactory<Program> host = HostWithFixedClock(out DateOnly today);
        HttpClient client = host.CreateClient();
        await SignIn(client);
        TodoViewModel late = await CreateTodo(client, "Yesterday", today.AddDays(-1));
        await CreateTodo(client, "Today", today);
        await CreateTodo(client, "Tomorrow", today.AddDays(1));
        await CreateTodo(client, "Never");

        (await Titles(client, "?overdue=true")).Should().Equal("Yesterday");
        (await Titles(client, "?overdue=false")).Should().BeEquivalentTo("Today", "Tomorrow", "Never");
        (await Titles(client, "")).Should().BeEquivalentTo("Yesterday", "Today", "Tomorrow", "Never");

        (await client.PostAsync(Routes.Todos.Complete.Replace("{id}", late.Id), null)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await Titles(client, "?overdue=true")).Should().BeEmpty(because: "a completed todo isn't overdue");
        (await Titles(client, "?completed=true&overdue=true")).Should().BeEmpty();
        (await Titles(client, "?completed=true&overdue=false")).Should().Equal("Yesterday");
    }

    [Fact(DisplayName = "L6 TodoGetListQuery: overdue todos are paged, none repeated")]
    public async Task Overdue_IsPaged()
    {
        await SignIn(Client);
        await CreateTodo(Client, "First", new DateOnly(2020, 1, 1));
        await CreateTodo(Client, "Second", new DateOnly(2020, 1, 1));
        await CreateTodo(Client, "Never");

        Page<TodoViewModel> first = await ReadPage(Client, "?overdue=true&limit=1");
        Page<TodoViewModel> second = await ReadPage(Client, $"?overdue=true&limit=1&cursor={Uri.EscapeDataString(first.NextCursor!)}");

        first.Data.Select(todo => todo.Title).Should().Equal("Second");
        second.Data.Select(todo => todo.Title).Should().Equal("First");
        second.NextCursor.Should().BeNull();
    }

    [Fact(DisplayName = "L7 TodoGetListQuery: an overdue that isn't a boolean is a 400")]
    public async Task Overdue_NotABoolean_IsMalformed()
    {
        await SignIn(Client);

        await ShouldFail(await Client.GetAsync($"{Routes.Todos.Collection}?overdue=maybe"), HttpStatusCode.BadRequest, "request.malformed");
    }

    [Fact(DisplayName = "L8 TodoGetListQuery: another organization's overdue todo isn't listed")]
    public async Task Overdue_HidesOtherOrganizations()
    {
        await SignIn(Client);
        await CreateTodo(Client, "Private", new DateOnly(2020, 1, 1));
        HttpClient outsider = _factory.CreateClient();
        await SignIn(outsider);

        (await Titles(outsider, "?overdue=true")).Should().BeEmpty();
    }

    [Fact(DisplayName = "C1 Todo due dates: the OpenAPI document has the operation, its codes, the date and the filter")]
    public void OpenApiDocument_DescribesDueDates()
    {
        CodesOf("TodoSetDueDateCommand").Should().BeEquivalentTo(CodesOf("TodoUpdateCommand"));

        OpenApiDocument document = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        document.Paths[DueDatePath].Operations![HttpMethod.Put].OperationId.Should().Be("TodoSetDueDateCommand");
        document.Paths["/api/v1/todos"].Operations![HttpMethod.Get].Parameters!.Select(parameter => parameter.Name).Should().Contain("overdue");

        IOpenApiSchema body = document.Components!.Schemas![nameof(TodoDueDateDTO)];
        body.Required.Should().Contain("dueDate");
        body.Properties!["dueDate"].Format.Should().Be("date");
        body.Properties["dueDate"].Type.Should().Be(JsonSchemaType.String | JsonSchemaType.Null);
        document.Components.Schemas[nameof(TodoViewModel)].Properties!["dueDate"].Format.Should().Be("date");
    }

    private Dictionary<int, IReadOnlyList<string>> CodesOf(string operation) =>
        _factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items
            .SelectMany(group => group.Items)
            .Single(item => item.ActionDescriptor.EndpointMetadata.OfType<IEndpointNameMetadata>().Any(name => name.EndpointName == operation))
            .ActionDescriptor.EndpointMetadata.OfType<ErrorResponseMetadata>()
            .ToDictionary(metadata => metadata.StatusCode, metadata => metadata.Codes);

    // Stopped at the time it's made, so a test that runs over midnight still has one "today", and tokens stay valid.
    private WebApplicationFactory<Program> HostWithFixedClock(out DateOnly today)
    {
        DateTime now = DateTime.UtcNow;
        today = DateOnly.FromDateTime(now);

        return _factory.WithOwnDatabase(
            $"due-dates-{Guid.NewGuid():N}",
            configure: builder => builder.ConfigureTestServices(services => services.AddSingleton<IDateTimeService>(new FixedClock(now))));
    }

    // Each test signs up a fresh user, who gets their own organization: tests share one in-memory database.
    private static async Task SignIn(HttpClient client)
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        client.SetBearerToken(await client.CreateSoloUser(credentials.Email, credentials.Password));
    }

    private static async Task<TodoViewModel> CreateTodo(HttpClient client, string title = "Pay the rent", DateOnly? dueDate = null)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = title });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        TodoViewModel todo = (await response.Content.ReadResourceAsync<TodoViewModel>())!;

        if (dueDate is { } due)
            (await SetDueDate(client, todo.Id, due.ToString("yyyy-MM-dd"))).StatusCode.Should().Be(HttpStatusCode.OK);

        return todo;
    }

    private static Task<HttpResponseMessage> SetDueDate(HttpClient client, string id, string? dueDate) =>
        client.PutAsync(DueDate(id), new StringContent(
            $$"""{ "dueDate": {{(dueDate is null ? "null" : $"\"{dueDate}\"")}} }""", Encoding.UTF8, "application/json"));

    private static async Task ShouldBeDue(HttpResponseMessage response, string? dueDate)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();

        if (dueDate is null)
            body.TryGetProperty("dueDate", out _).Should().BeFalse(because: "the API leaves null fields out");
        else
            body.GetProperty("dueDate").GetString().Should().Be(dueDate);
    }

    private static async Task ShouldFail(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be(code);
    }

    private static async Task<string[]> Titles(HttpClient client, string query) =>
        [.. (await ReadPage(client, query)).Data.Select(todo => todo.Title)];

    private static async Task<Page<TodoViewModel>> ReadPage(HttpClient client, string query)
    {
        HttpResponseMessage response = await client.GetAsync($"{Routes.Todos.Collection}{query}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadPageAsync<TodoViewModel>();
    }

    private static string Item(string id) => Routes.Todos.Item.Replace("{id}", id);

    private static string DueDate(string id) => DueDatePath.Replace("{id}", id);

    private sealed class FixedClock(DateTime now) : IDateTimeService
    {
        public DateTime UtcNow { get; } = now;
    }
}
