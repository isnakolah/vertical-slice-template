using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;

namespace VerticalSlice.Api.Tests.Integration.Features.Contract;

/// <summary>
/// The OpenAPI document describes what's on the wire: the headers HttpContractOperationFilter adds, the merge-patch
/// body, and problem schemas with exactly the fields ToProblemDetails writes.
/// </summary>
public class OpenApiContractTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private readonly OpenApiDocument _document = factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");

    [Fact(DisplayName = "OpenAPI: every route is under /api/v1, except the health checks")]
    public void EveryRoute_IsVersioned()
    {
        // /health and /health/ready are for container probes, not clients, so they aren't part of a version of the API.
        _document.Paths.Keys.Where(path => path is not ("/health" or "/health/ready"))
            .Should().OnlyContain(path => path.StartsWith("/api/v1/", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "OpenAPI: every response documents Request-Id")]
    public void EveryResponse_DocumentsRequestId()
    {
        foreach ((string path, IOpenApiPathItem item) in _document.Paths)
        foreach ((HttpMethod method, OpenApiOperation operation) in item.Operations!)
        foreach ((string status, IOpenApiResponse response) in operation.Responses!)
            response.Headers.Should().ContainKey("Request-Id", because: $"{method} {path} {status} carries it");
    }

    [Fact(DisplayName = "OpenAPI: a create documents 201 with Location and ETag, and the Idempotency-Key it takes")]
    public void Create_Documents201LocationAndETag()
    {
        OpenApiOperation create = Operation("/api/v1/todos", HttpMethod.Post);

        create.Responses!["201"].Headers.Should().ContainKeys("Location", "ETag", "Idempotent-Replayed");
        create.Parameters.Should().Contain(parameter => parameter.Name == "Idempotency-Key" && parameter.In == ParameterLocation.Header && !parameter.Required);
    }

    [Fact(DisplayName = "OpenAPI: a GET of a versioned resource documents If-None-Match and 304")]
    public void VersionedGet_Documents304()
    {
        OpenApiOperation get = Operation("/api/v1/todos/{id}", HttpMethod.Get);

        get.Parameters.Should().Contain(parameter => parameter.Name == "If-None-Match");
        get.Responses.Should().ContainKey("304");
        get.Responses!["200"].Headers.Should().ContainKey("ETag");
    }

    [Fact(DisplayName = "OpenAPI: PUT, PATCH and DELETE of a versioned resource take If-Match")]
    public void Writes_TakeIfMatch()
    {
        foreach (HttpMethod method in new[] { HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
            Operation("/api/v1/todos/{id}", method).Parameters.Should().Contain(parameter => parameter.Name == "If-Match", because: $"{method} guards against lost updates");
    }

    [Fact(DisplayName = "OpenAPI: a PATCH body is application/merge-patch+json")]
    public void Patch_IsMergePatch()
    {
        Operation("/api/v1/todos/{id}", HttpMethod.Patch).RequestBody!.Content.Should().ContainSingle()
            .Which.Key.Should().Be("application/merge-patch+json");
    }

    [Fact(DisplayName = "OpenAPI: a delete documents 204")]
    public void Delete_Documents204()
    {
        Operation("/api/v1/todos/{id}", HttpMethod.Delete).Responses.Should().ContainKey("204").And.NotContainKey("200");
    }

    [Fact(DisplayName = "OpenAPI: a rate-limited endpoint documents 429 with Retry-After")]
    public void RateLimited_Documents429()
    {
        IOpenApiResponse tooMany = Operation("/api/v1/auth/login", HttpMethod.Post).Responses!["429"];

        tooMany.Headers.Should().ContainKey("Retry-After");
        tooMany.Content.Should().ContainKey("application/problem+json");
    }

    [Fact(DisplayName = "OpenAPI: a 503 documents Retry-After")]
    public void Unavailable_DocumentsRetryAfter()
    {
        Operation("/api/v1/auth/login/{provider}", HttpMethod.Post).Responses!["503"].Headers.Should().ContainKey("Retry-After");
    }

    [Fact(DisplayName = "OpenAPI: a problem schema has the fields ToProblemDetails writes, and none of the old envelope's")]
    public void ProblemSchema_MatchesTheWire()
    {
        IOpenApiSchema problem = Operation("/api/v1/todos/{id}", HttpMethod.Get).Responses!["404"].Content!["application/problem+json"].Schema!;

        problem.Properties!.Keys.Should().Contain(["type", "title", "status", "detail", "code", "traceId"]);
        problem.Properties.Keys.Should().NotContain(["success", "message", "timestamp"]);
        problem.Required.Should().BeEquivalentTo("type", "title", "status", "detail", "code", "traceId");
    }

    [Fact(DisplayName = "OpenAPI: an endpoint that needs a token says so, and one that doesn't has no security requirement")]
    public void Security_MatchesAuthorization()
    {
        (_document.Security ?? []).Should().BeEmpty(because: "a requirement for the whole document would cover sign-in too");

        Operation("/api/v1/todos", HttpMethod.Get).Security.Should().ContainSingle();

        Operation("/api/v1/auth/login", HttpMethod.Post).Security.Should().BeNullOrEmpty();
        Operation("/api/v1/auth/login/{provider}", HttpMethod.Post).Security.Should().BeNullOrEmpty();
        Operation("/api/v1/auth/refresh", HttpMethod.Post).Security.Should().BeNullOrEmpty();
        Operation("/api/v1/auth/register", HttpMethod.Post).Security.Should().BeNullOrEmpty();
        Operation("/health", HttpMethod.Get).Security.Should().BeNullOrEmpty();
        Operation("/health/ready", HttpMethod.Get).Security.Should().BeNullOrEmpty();
    }

    [Fact(DisplayName = "OpenAPI: every endpoint's text is in its request's doc comment, not its route attribute")]
    public void EveryEndpoint_IsDocumentedInItsDocComment()
    {
        Type[] requests = typeof(Routes).Assembly.GetTypes()
            .Where(type => type.IsDefined(typeof(QueryAttribute), inherit: false) || type.IsDefined(typeof(CommandAttribute), inherit: false))
            .ToArray();

        requests.Should().NotBeEmpty();

        // The build accepts text in either place (ELG025 only refuses both, or neither), so this keeps them alike.
        requests.Where(type => type.GetCustomAttributes(inherit: false)
                .Any(attribute => attribute is QueryAttribute { Summary.Length: > 0 } or QueryAttribute { Description.Length: > 0 }
                    or CommandAttribute { Summary.Length: > 0 } or CommandAttribute { Description.Length: > 0 }))
            .Should().BeEmpty(because: "a doc comment shows on hover and links the names it uses; see \"Add a feature\" in README.md");
    }

    [Fact(DisplayName = "OpenAPI: every parameter is named as it's sent and described")]
    public void EveryParameter_IsNamedAndDescribed()
    {
        foreach ((string name, OpenApiOperation operation) in Operations())
        foreach (IOpenApiParameter parameter in operation.Parameters ?? [])
        {
            parameter.Description.Should().NotBeNullOrWhiteSpace(because: $"{name} takes {parameter.Name}: add a <param> for it to the request's doc comment if it's the feature's own");

            if (parameter.In != ParameterLocation.Header)
                parameter.Name.Should().MatchRegex("^[a-z][a-zA-Z0-9]*$", because: $"{name} takes it in camelCase");
        }
    }

    [Fact(DisplayName = "OpenAPI: a merge patch documents its members as bare values, nullable only when null clears them")]
    public void Patch_DocumentsBareValues()
    {
        IOpenApiSchema patch = _document.Components!.Schemas!["TodoPatchDTO"];

        patch.Required.Should().BeNullOrEmpty(because: "a member left out of a patch keeps its value");
        patch.Properties!["title"].Type.Should().Be(JsonSchemaType.String);
        patch.Properties["notes"].Type.Should().Be(JsonSchemaType.String | JsonSchemaType.Null);
    }

    [Fact(DisplayName = "OpenAPI: a request body requires what its rules refuse to go without, and nothing else")]
    public void Request_RequiresWhatItsRulesDo()
    {
        IDictionary<string, IOpenApiSchema> schemas = _document.Components!.Schemas!;

        schemas["TodoCreateDTO"].Required.Should().BeEquivalentTo("title");
        schemas["UserCreateRequestDTO"].Required.Should().BeEquivalentTo("firstName", "lastName", "email", "password", "phoneNumber");
        schemas["OrganizationCreateRequestDTO"].Required.Should().BeEquivalentTo("name", "slug", "addresses");
        schemas["FeatureStateDTO"].Required.Should().BeEquivalentTo("enabled");
        schemas["FeatureStateDTO"].Properties!["enabled"].Type.Should().Be(JsonSchemaType.Boolean, because: "null is refused");
    }

    [Fact(DisplayName = "OpenAPI: a response requires the members that are always sent; the rest are left out, never null")]
    public void Response_RequiresWhatIsAlwaysSent()
    {
        IOpenApiSchema todo = _document.Components!.Schemas!["TodoViewModel"];

        todo.Required.Should().BeEquivalentTo("id", "title", "completed", "createdAt", "updatedAt");
        todo.Properties!.Values.Should().OnlyContain(member => (member.Type & JsonSchemaType.Null) != JsonSchemaType.Null);

        _document.Components.Schemas["TodoViewModelPage"].Required.Should().BeEquivalentTo("data");
    }

    [Fact(DisplayName = "OpenAPI: booleans are adjectives (completed, not isCompleted) and never null in a response")]
    public void Booleans_AreAdjectives()
    {
        foreach ((string schema, IOpenApiSchema type) in _document.Components!.Schemas!)
        foreach ((string name, IOpenApiSchema member) in type.Properties ?? new Dictionary<string, IOpenApiSchema>())
        {
            if (member.Type is not { } kind || !kind.HasFlag(JsonSchemaType.Boolean))
                continue;

            name.Should().NotMatchRegex("^(is|has)[A-Z]", because: $"{schema}.{name} is a boolean on the wire");
            kind.Should().Be(JsonSchemaType.Boolean, because: $"{schema}.{name} is true or false, never null");
        }
    }

    [Fact(DisplayName = "OpenAPI: every body has an example with all its required members")]
    public void EveryBody_HasACompleteExample()
    {
        foreach ((string name, OpenApiOperation operation) in Operations())
        {
            foreach (IOpenApiMediaType content in operation.RequestBody?.Content?.Values ?? [])
                ShouldBeComplete(content.Example, content.Schema!, $"{name}'s request");

            foreach ((string status, IOpenApiResponse response) in operation.Responses!)
            foreach (IOpenApiMediaType content in response.Content?.Values ?? [])
            {
                if (status.StartsWith('2'))
                {
                    ShouldBeComplete(content.Example, content.Schema!, $"{name}'s {status}");
                    continue;
                }

                string[] codes = content.Schema!.Properties!["code"].Enum!.Select(code => code!.GetValue<string>()).ToArray();
                content.Examples!.Keys.Should().BeEquivalentTo(codes, because: $"{name}'s {status} shows each problem it can be");

                foreach (IOpenApiExample example in content.Examples.Values)
                    ShouldBeComplete(example.Value, content.Schema, $"{name}'s {status}");
            }
        }
    }

    [Fact(DisplayName = "OpenAPI: every request example passes its own rules, so it can be sent as it is")]
    public void EveryRequestExample_IsValid()
    {
        JsonSerializerOptions json = factory.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;

        (string Path, HttpMethod Method, Type Body)[] bodies = factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items
            .SelectMany(group => group.Items)
            .SelectMany(endpoint => endpoint.ParameterDescriptions.Where(parameter => parameter.Source.Id == "Body").Select(parameter => ("/" + endpoint.RelativePath, new HttpMethod(endpoint.HttpMethod!), parameter.Type)))
            .ToArray();

        bodies.Should().NotBeEmpty();

        foreach ((string path, HttpMethod method, Type body) in bodies)
        {
            JsonNode example = Operation(path, method).RequestBody!.Content!.Values.Single().Example!;
            object request = example.Deserialize(body, json)!;

            // The generated validators also check nested bodies; they're registered by type, so call Check<T> for this one.
            ValidationErrors errors = (ValidationErrors)typeof(Validation).GetMethod(nameof(Validation.Check))!.MakeGenericMethod(body).Invoke(null, [request, null])!;

            errors.ByField.Should().BeEmpty(because: $"the example of {method} {path} must be a request that works");
        }
    }

    [Fact(DisplayName = "OpenAPI: an endpoint with an ID or a body documents what binding can refuse: 400 request.malformed and 415")]
    public void BindingFailures_AreDocumented()
    {
        string[] CodesOf(OpenApiOperation operation, string status) =>
            operation.Responses![status].Content!["application/problem+json"].Schema!.Properties!["code"].Enum!.Select(code => code!.GetValue<string>()).ToArray();

        CodesOf(Operation("/api/v1/todos/{id}", HttpMethod.Get), "400").Should().Contain("request.malformed");
        CodesOf(Operation("/api/v1/todos", HttpMethod.Post), "400").Should().Contain(["request.malformed", "request.invalid"]);
        CodesOf(Operation("/api/v1/todos", HttpMethod.Post), "415").Should().Equal("request.unsupported_media_type");
        Operation("/api/v1/todos/{id}", HttpMethod.Get).Responses.Should().NotContainKey("415");
    }

    [Fact(DisplayName = "OpenAPI: the operations, with their IDs, are the ones in operations.txt")]
    public void Operations_AreFrozen()
    {
        string[] actual = Operations().Select(operation => $"{operation.Name} {operation.Operation.OperationId}").Order(StringComparer.Ordinal).ToArray();
        string[] frozen = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Features", "Contract", "operations.txt"));

        actual.Should().Equal(frozen, because:
            "generated clients and agents name their methods after operation IDs, so removing or renaming one breaks them. "
            + "Building the API adds a new endpoint's line to Features/Contract/operations.txt (on Windows or CI, run "
            + "apps/api/scripts/export-openapi.sh with OPENAPI_OPERATIONS_FILE set); it never removes one, so a line the "
            + "API no longer serves is a removed or renamed operation: see Versioning in README.md");
    }

    private void ShouldBeComplete(JsonNode? example, IOpenApiSchema schema, string where)
    {
        example.Should().NotBeNull(because: $"{where} needs an example");

        // A reference has no members of its own until it's looked up.
        if (schema is OpenApiSchemaReference { Reference.Id: { } id })
            schema = _document.Components!.Schemas![id];

        if (schema.Type == JsonSchemaType.Array)
        {
            foreach (JsonNode? item in example!.AsArray())
                ShouldBeComplete(item, schema.Items!, where);

            return;
        }

        if (schema.Properties is not { Count: > 0 } properties)
            return;

        JsonObject body = example!.AsObject();
        (schema.Required ?? new HashSet<string>()).Should().BeSubsetOf(body.Select(member => member.Key), because: $"{where} always has them: add [Example] to the member");
        body.Select(member => member.Key).Should().BeSubsetOf(properties.Keys, because: $"{where} has no others");

        foreach ((string name, JsonNode? value) in body)
            ShouldBeComplete(value, properties[name], $"{where}, {name},");
    }

    private IEnumerable<(string Name, OpenApiOperation Operation)> Operations() =>
        from path in _document.Paths
        from operation in path.Value.Operations!
        select ($"{operation.Key} {path.Key}", operation.Value);

    private OpenApiOperation Operation(string path, HttpMethod method) => _document.Paths[path].Operations![method];
}
