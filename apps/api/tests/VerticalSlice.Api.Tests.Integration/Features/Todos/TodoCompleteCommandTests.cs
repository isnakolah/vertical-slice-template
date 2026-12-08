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
/// POST /api/v1/todos/{id}/complete, an action on a todo. It's idempotent: completing a completed todo returns it
/// unchanged, so a retried request gets the same answer. Its only client error of its own is <c>TodoErrors.NotFound</c>.
/// </summary>
public class TodoCompleteCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private const string CompletePath = "/api/v1/todos/{id}/complete";

    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "TodoCompleteCommand: an open todo returns 200 with the completed todo, bare")]
    public async Task OpenTodo_ReturnsCompletedTodo()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client, "Finish me");

        HttpResponseMessage response = await Client.PostAsync(Complete(todo.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.TryGetProperty("success", out _).Should().BeFalse(because: "a success body is the resource, with no envelope");
        body.GetProperty("id").GetString().Should().Be(todo.Id);
        body.GetProperty("completed").GetBoolean().Should().BeTrue();
        body.GetProperty("completedAt").ValueKind.Should().Be(JsonValueKind.String);
        response.Headers.ETag.Should().NotBeNull(because: "a todo carries its version");
    }

    [Fact(DisplayName = "TodoCompleteCommand: an unknown todo returns a 404 problem with the error's code")]
    public async Task UnknownTodo_ReturnsNotFoundProblem()
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.PostAsync(Complete(FakeData.UnknownId), null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("status").GetInt32().Should().Be(404);
        problem.GetProperty("code").GetString().Should().Be("todo.not_found");
        problem.GetProperty("type").GetString().Should().EndWith("/problems/todo.not_found");
        problem.GetProperty("title").GetString().Should().Be("Todo not found");
        problem.GetProperty("detail").GetString().Should().StartWith("No todo with id '");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
        problem.TryGetProperty("success", out _).Should().BeFalse(because: "problem details carry no envelope fields");
    }

    [Fact(DisplayName = "TodoCompleteCommand: completing a completed todo returns 200 with it unchanged, keeping the first completion time")]
    public async Task CompletedTodo_ReturnsItUnchanged()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client, "Finish me once");
        HttpResponseMessage firstResponse = await Client.PostAsync(Complete(todo.Id), null);
        TodoViewModel? first = await firstResponse.Content.ReadResourceAsync<TodoViewModel>();

        HttpResponseMessage response = await Client.PostAsync(Complete(todo.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        TodoViewModel? again = await response.Content.ReadResourceAsync<TodoViewModel>();
        again!.CompletedAt.Should().Be(first!.CompletedAt, because: "a repeated completion must not move it");
        response.ETag.Should().Be(firstResponse.ETag, because: "nothing was saved the second time");
    }

    [Fact(DisplayName = "TodoCompleteCommand: another organization's todo returns 404")]
    public async Task OtherOrganizationsTodo_ReturnsNotFound()
    {
        await SignIn(Client);
        TodoViewModel mine = await CreateTodo(Client, "Private");

        HttpClient outsider = _factory.CreateClient();
        await SignIn(outsider);

        HttpResponseMessage response = await outsider.PostAsync(Complete(mine.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("todo.not_found");
    }

    [Fact(DisplayName = "TodoCompleteCommand: the endpoint documents one problem response per error status, named after its errors")]
    public void Endpoint_DocumentsItsErrors()
    {
        ApiDescription description = _factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items
            .SelectMany(group => group.Items)
            .Single(item => item.ActionDescriptor.EndpointMetadata.OfType<IEndpointNameMetadata>().Any(name => name.EndpointName == "TodoCompleteCommand"));

        Dictionary<int, ApiResponseType> responses = description.SupportedResponseTypes.ToDictionary(response => response.StatusCode);

        responses[200].Type.Should().Be(typeof(TodoViewModel));
        responses[404].ApiResponseFormats.Select(format => format.MediaType).Should().Contain("application/problem+json");
        responses[409].ApiResponseFormats.Select(format => format.MediaType).Should().Contain("application/problem+json");

        description.ActionDescriptor.EndpointMetadata.OfType<ErrorResponseMetadata>()
            .ToDictionary(metadata => metadata.StatusCode, metadata => metadata.Codes)
            .Should().BeEquivalentTo(new Dictionary<int, string[]>
            {
                // An ID that can't be read, and the idempotency filter's [FailsWith]: POST endpoints take an Idempotency-Key.
                [400] = ["request.malformed", "idempotency.key_invalid"],
                // The authentication challenge, documented for every [Authorize] endpoint.
                [401] = ["request.unauthenticated"],
                // The feature gate's [FailsWith], not the handler's.
                [403] = ["feature.disabled"],
                [404] = ["todo.not_found"],
                [409] = ["idempotency.in_progress", "persistence.duplicate", "persistence.reference_missing", "persistence.changed"],
                [422] = ["idempotency.key_reused"],
                [500] = ["server.error"],
                // The idempotency filter fails closed while the cache is down.
                [503] = ["cache.unavailable"],
            });
    }

    [Fact(DisplayName = "TodoCompleteCommand: each problem response's schema lists exactly the codes that status can carry")]
    public void OpenApiDocument_ListsTheCodesPerStatus()
    {
        OpenApiOperation operation = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1")
            .Paths[CompletePath].Operations![HttpMethod.Post];

        string[] CodesOf(string status) =>
            operation.Responses![status].Content!["application/problem+json"].Schema!.Properties!["code"].Enum!
                .Select(code => code!.GetValue<string>()).ToArray();

        CodesOf("403").Should().BeEquivalentTo("feature.disabled");
        CodesOf("404").Should().BeEquivalentTo("todo.not_found");
        CodesOf("409").Should().BeEquivalentTo("idempotency.in_progress", "persistence.duplicate", "persistence.reference_missing", "persistence.changed");
        CodesOf("500").Should().BeEquivalentTo("server.error");

        operation.Responses!["409"].Content!["application/problem+json"].Schema!.Properties.Should().ContainKey("errors");
        operation.Responses["404"].Content!["application/problem+json"].Schema!.Properties.Should().NotContainKey("errors");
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

    private static string Complete(string id) => Routes.Todos.Complete.Replace("{id}", id);
}
