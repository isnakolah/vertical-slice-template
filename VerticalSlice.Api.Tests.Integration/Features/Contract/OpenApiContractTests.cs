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

    [Fact(DisplayName = "OpenAPI: every route is under /api/v1, except the health check")]
    public void EveryRoute_IsVersioned()
    {
        // /health is for container probes, not clients, so it isn't part of a version of the API.
        _document.Paths.Keys.Where(path => path != "/health")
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

    private OpenApiOperation Operation(string path, HttpMethod method) => _document.Paths[path].Operations![method];
}
