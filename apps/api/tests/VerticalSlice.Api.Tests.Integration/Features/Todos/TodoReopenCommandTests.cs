using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Features.Todos;

/// <summary>
/// POST /api/v1/todos/{id}/reopen, the inverse of complete: cases R1–R10 of docs/issues/todos-reopen.md.
/// It's idempotent: reopening an open todo returns it unchanged. Its only client error of its own is <c>TodoErrors.NotFound</c>.
/// </summary>
public class TodoReopenCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    // The route is the contract; spelled out here rather than read from Routes, so these tests compile before the endpoint exists.
    private const string ReopenPath = "/api/v1/todos/{id}/reopen";

    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "R1 TodoReopenCommand: a completed todo returns 200 with the open todo, bare, and a new ETag")]
    public async Task CompletedTodo_ReturnsOpenTodo()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client, "Finish me");
        HttpResponseMessage completed = await CompleteTodo(Client, todo.Id);

        HttpResponseMessage response = await Client.PostAsync(Reopen(todo.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.TryGetProperty("success", out _).Should().BeFalse(because: "a success body is the resource, with no envelope");
        body.GetProperty("id").GetString().Should().Be(todo.Id);
        body.GetProperty("title").GetString().Should().Be("Finish me");
        body.GetProperty("completed").GetBoolean().Should().BeFalse();
        body.TryGetProperty("completedAt", out _).Should().BeFalse(because: "the API leaves null fields out, and an open todo has no completion time");
        response.ETag.Should().NotBe(completed.ETag, because: "reopening a completed todo saves a change");
    }

    [Fact(DisplayName = "R2 TodoReopenCommand: reopening an open todo returns 200 with it unchanged")]
    public async Task OpenTodo_ReturnsItUnchanged()
    {
        await SignIn(Client);
        HttpResponseMessage created = await Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = "Finish me" });
        TodoViewModel todo = (await created.Content.ReadResourceAsync<TodoViewModel>())!;

        HttpResponseMessage response = await Client.PostAsync(Reopen(todo.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? reopened = await response.Content.ReadResourceAsync<TodoViewModel>();
        reopened.Should().BeEquivalentTo(todo, because: "an open todo has nothing to reopen");
        response.ETag.Should().Be(created.ETag, because: "nothing was saved");
    }

    [Fact(DisplayName = "R3 TodoReopenCommand: the reopen is saved, so a later GET shows the todo open")]
    public async Task Reopen_IsPersisted()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client, "Finish me");
        await CompleteTodo(Client, todo.Id);
        (await Client.PostAsync(Reopen(todo.Id), null)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage response = await Client.GetAsync(Item(todo.Id));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? fetched = await response.Content.ReadResourceAsync<TodoViewModel>();
        fetched!.Completed.Should().BeFalse();
        fetched.CompletedAt.Should().BeNull();
    }

    [Fact(DisplayName = "R4 TodoReopenCommand: a reopened todo can be completed again, with its completion time set again")]
    public async Task ReopenedTodo_CanBeCompletedAgain()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client, "Finish me");
        TodoViewModel first = (await (await CompleteTodo(Client, todo.Id)).Content.ReadResourceAsync<TodoViewModel>())!;
        (await Client.PostAsync(Reopen(todo.Id), null)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage response = await CompleteTodo(Client, todo.Id);

        TodoViewModel? again = await response.Content.ReadResourceAsync<TodoViewModel>();
        again!.Completed.Should().BeTrue();
        again.CompletedAt.Should().NotBeNull()
            .And.BeOnOrAfter(first.CompletedAt!.Value, because: "completing after a reopen records a new completion, not the old one");
    }

    [Fact(DisplayName = "R5 TodoReopenCommand: an unknown todo returns a 404 problem with the error's code")]
    public async Task UnknownTodo_ReturnsNotFoundProblem()
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.PostAsync(Reopen(FakeData.UnknownId), null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("status").GetInt32().Should().Be(404);
        problem.GetProperty("code").GetString().Should().Be("todo.not_found");
        problem.GetProperty("type").GetString().Should().EndWith("/problems/todo.not_found");
        problem.GetProperty("title").GetString().Should().Be("Todo not found");
        problem.GetProperty("detail").GetString().Should().StartWith("No todo with id '");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact(DisplayName = "R6 TodoReopenCommand: a deleted todo returns 404")]
    public async Task DeletedTodo_ReturnsNotFound()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client, "Finish me");
        await CompleteTodo(Client, todo.Id);
        (await Client.DeleteAsync(Item(todo.Id))).IsSuccessStatusCode.Should().BeTrue();

        HttpResponseMessage response = await Client.PostAsync(Reopen(todo.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("todo.not_found");
    }

    [Fact(DisplayName = "R7 TodoReopenCommand: another organization's todo returns 404 and stays completed")]
    public async Task OtherOrganizationsTodo_ReturnsNotFound()
    {
        await SignIn(Client);
        TodoViewModel mine = await CreateTodo(Client, "Private");
        await CompleteTodo(Client, mine.Id);

        HttpClient outsider = _factory.CreateClient();
        await SignIn(outsider);

        HttpResponseMessage response = await outsider.PostAsync(Reopen(mine.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("todo.not_found");

        TodoViewModel? stillMine = await (await Client.GetAsync(Item(mine.Id))).Content.ReadResourceAsync<TodoViewModel>();
        stillMine!.Completed.Should().BeTrue(because: "an outsider's request must change nothing");
    }

    [Fact(DisplayName = "R8 TodoReopenCommand: an unauthenticated request returns 401")]
    public async Task Unauthenticated_Returns401()
    {
        HttpResponseMessage response = await _factory.CreateClient().PostAsync(Reopen(FakeData.UnknownId), null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact(DisplayName = "R9 TodoReopenCommand: the endpoint documents one problem response per error status, named after its errors")]
    public void Endpoint_DocumentsItsErrors()
    {
        ApiDescription? description = _factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items
            .SelectMany(group => group.Items)
            .SingleOrDefault(item => item.ActionDescriptor.EndpointMetadata.OfType<IEndpointNameMetadata>().Any(name => name.EndpointName == "TodoReopenCommand"));

        description.Should().NotBeNull(because: "the API must expose an operation named TodoReopenCommand");

        Dictionary<int, ApiResponseType> responses = description!.SupportedResponseTypes.ToDictionary(response => response.StatusCode);
        responses[200].Type.Should().Be(typeof(TodoViewModel));
        responses[404].ApiResponseFormats.Select(format => format.MediaType).Should().Contain("application/problem+json");

        description.ActionDescriptor.EndpointMetadata.OfType<ErrorResponseMetadata>()
            .ToDictionary(metadata => metadata.StatusCode, metadata => metadata.Codes)
            .Should().BeEquivalentTo(new Dictionary<int, string[]>
            {
                [400] = ["request.malformed", "idempotency.key_invalid"],
                [401] = ["request.unauthenticated"],
                [403] = ["feature.disabled"],
                [404] = ["todo.not_found"],
                [409] = ["idempotency.in_progress", "persistence.duplicate", "persistence.reference_missing", "persistence.changed"],
                [422] = ["idempotency.key_reused"],
                [500] = ["server.error"],
                [503] = ["cache.unavailable"],
            });
    }

    [Fact(DisplayName = "R10 TodoReopenCommand: each problem response's schema lists exactly the codes that status can carry")]
    public void OpenApiDocument_ListsTheCodesPerStatus()
    {
        OpenApiDocument document = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        document.Paths.Keys.Should().Contain(ReopenPath);
        OpenApiOperation operation = document.Paths[ReopenPath].Operations![HttpMethod.Post];

        string[] CodesOf(string status) =>
            operation.Responses![status].Content!["application/problem+json"].Schema!.Properties!["code"].Enum!
                .Select(code => code!.GetValue<string>()).ToArray();

        CodesOf("403").Should().BeEquivalentTo("feature.disabled");
        CodesOf("404").Should().BeEquivalentTo("todo.not_found");
        CodesOf("409").Should().BeEquivalentTo("idempotency.in_progress", "persistence.duplicate", "persistence.reference_missing", "persistence.changed");
        CodesOf("500").Should().BeEquivalentTo("server.error");
    }

    // Each test signs up a fresh user, who gets their own organization: tests share one in-memory database.
    private static async Task SignIn(HttpClient client)
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        client.SetBearerToken(await client.CreateSoloUser(credentials.Email, credentials.Password));
    }

    private static async Task<TodoViewModel> CreateTodo(HttpClient client, string title)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = title });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadResourceAsync<TodoViewModel>())!;
    }

    private static async Task<HttpResponseMessage> CompleteTodo(HttpClient client, string id)
    {
        HttpResponseMessage response = await client.PostAsync(Routes.Todos.Complete.Replace("{id}", id), null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return response;
    }

    private static string Item(string id) => Routes.Todos.Item.Replace("{id}", id);

    private static string Reopen(string id) => ReopenPath.Replace("{id}", id);
}
