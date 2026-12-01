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
/// PUT /api/todos/{id}/complete, the first endpoint on errors as values: its outcome declares
/// <c>TodoErrors.NotFound</c> (404) and <c>TodoErrors.AlreadyCompleted</c> (409).
/// </summary>
public class TodoCompleteCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "TodoCompleteCommand: an open todo returns 200 with the completed todo in ApiResponse")]
    public async Task OpenTodo_ReturnsCompletedTodo()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client, "Finish me");

        HttpResponseMessage response = await Client.PutAsync(Complete(todo.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("success").GetBoolean().Should().BeTrue();
        body.GetProperty("data").GetProperty("isCompleted").GetBoolean().Should().BeTrue();
        body.GetProperty("data").GetProperty("completedOn").ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact(DisplayName = "TodoCompleteCommand: an unknown todo returns a 404 problem with the error's code")]
    public async Task UnknownTodo_ReturnsNotFoundProblem()
    {
        await SignIn(Client);

        HttpResponseMessage response = await Client.PutAsync(Complete(FakeData.UnknownId), null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("status").GetInt32().Should().Be(404);
        problem.GetProperty("code").GetString().Should().Be("todo.not_found");
        problem.GetProperty("detail").GetString().Should().Be("Todo not found");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
        // The fields ApiResponse failures send, so clients read every error the same way.
        problem.GetProperty("success").GetBoolean().Should().BeFalse();
        problem.GetProperty("message").GetString().Should().Be("Todo not found");
    }

    [Fact(DisplayName = "TodoCompleteCommand: completing a completed todo returns a 409 problem and keeps the first completion time")]
    public async Task CompletedTodo_ReturnsConflictProblem()
    {
        await SignIn(Client);
        TodoViewModel todo = await CreateTodo(Client, "Finish me once");
        TodoViewModel? first = await (await Client.PutAsync(Complete(todo.Id), null)).Content.ReadDataAsync<TodoViewModel>();

        HttpResponseMessage response = await Client.PutAsync(Complete(todo.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("status").GetInt32().Should().Be(409);
        problem.GetProperty("code").GetString().Should().Be("todo.already_completed");
        problem.GetProperty("detail").GetString().Should().StartWith("The todo was already completed at ");
        problem.GetProperty("success").GetBoolean().Should().BeFalse();
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();

        TodoViewModel? stored = await (await Client.GetAsync(Routes.Todos.GetById.Replace("{id}", todo.Id))).Content.ReadDataAsync<TodoViewModel>();
        stored!.CompletedOn.Should().Be(first!.CompletedOn, because: "the refused completion must not move it");
    }

    [Fact(DisplayName = "TodoCompleteCommand: another organization's todo returns 404")]
    public async Task OtherOrganizationsTodo_ReturnsNotFound()
    {
        await SignIn(Client);
        TodoViewModel mine = await CreateTodo(Client, "Private");

        HttpClient outsider = _factory.CreateClient();
        await SignIn(outsider);

        HttpResponseMessage response = await outsider.PutAsync(Complete(mine.Id), null);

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

        responses[200].Type.Should().Be(typeof(ApiResponse<TodoViewModel>));
        responses[404].ApiResponseFormats.Select(format => format.MediaType).Should().Contain("application/problem+json");
        responses[409].ApiResponseFormats.Select(format => format.MediaType).Should().Contain("application/problem+json");

        description.ActionDescriptor.EndpointMetadata.OfType<ErrorResponseMetadata>().Should().BeEquivalentTo(
        [
            // From the feature gate's [FailsWith], not the handler.
            new ErrorResponseMetadata(403, "FeatureErrors.Disabled", ["feature.disabled"], HasFieldErrors: false),
            new ErrorResponseMetadata(404, "TodoErrors.NotFound", ["todo.not_found"], HasFieldErrors: false),
            new ErrorResponseMetadata(409, "TodoErrors.AlreadyCompleted, PersistenceErrors.Duplicate, PersistenceErrors.ReferenceMissing",
                ["todo.already_completed", "persistence.duplicate", "persistence.reference_missing"], HasFieldErrors: true),
            new ErrorResponseMetadata(500, "PersistenceErrors.SaveFailed, ServerErrors.Unexpected",
                ["persistence.save_failed", "server.unexpected"], HasFieldErrors: false),
        ]);
    }

    [Fact(DisplayName = "TodoCompleteCommand: the OpenAPI document lists the 404 and 409 with their error names")]
    public void OpenApiDocument_ListsTheErrors()
    {
        OpenApiOperation operation = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1")
            .Paths["/api/todos/{id}/complete"].Operations![HttpMethod.Put];

        operation.Responses!["404"].Description.Should().Be("TodoErrors.NotFound");
        operation.Responses["409"].Description.Should().Be("TodoErrors.AlreadyCompleted, PersistenceErrors.Duplicate, PersistenceErrors.ReferenceMissing");
        operation.Responses["500"].Description.Should().Be("PersistenceErrors.SaveFailed, ServerErrors.Unexpected");
    }

    [Fact(DisplayName = "TodoCompleteCommand: each problem response's schema lists exactly the codes that status can carry")]
    public void OpenApiDocument_ListsTheCodesPerStatus()
    {
        OpenApiOperation operation = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1")
            .Paths["/api/todos/{id}/complete"].Operations![HttpMethod.Put];

        string[] CodesOf(string status) =>
            operation.Responses![status].Content!["application/problem+json"].Schema!.Properties!["code"].Enum!
                .Select(code => code!.GetValue<string>()).ToArray();

        // A save's Changed is answered as TodoErrors.NotFound, so it's documented as that, under 404.
        CodesOf("403").Should().Equal("feature.disabled");
        CodesOf("404").Should().Equal("todo.not_found");
        CodesOf("409").Should().Equal("todo.already_completed", "persistence.duplicate", "persistence.reference_missing");
        CodesOf("500").Should().Equal("persistence.save_failed", "server.unexpected");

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
        HttpResponseMessage response = await client.PostAsJsonAsync(Routes.Todos.Create, new TodoCreateDTO { Title = title });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadDataAsync<TodoViewModel>())!;
    }

    private static string Complete(string id) => Routes.Todos.Complete.Replace("{id}", id);
}
