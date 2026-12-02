using System.Globalization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Api;

/// <summary>
/// Documents the protocol every endpoint follows, which ASP.NET's own metadata leaves out of the OpenAPI document:
/// <list type="bullet">
/// <item><c>Request-Id</c> on every response (<see cref="ApiHeadersMiddleware"/>).</item>
/// <item><c>Location</c> on a 201, and <c>ETag</c> on any success whose body has a version (<see cref="IVersioned"/>).</item>
/// <item>For a GET of a versioned resource, <c>If-None-Match</c> and the 304 it can answer with.</item>
/// <item>For a POST or PATCH that takes one, the optional <c>Idempotency-Key</c> and the <c>Idempotent-Replayed</c> header on a replay
/// (<see cref="IdempotencyFilter{TRequest}"/>).</item>
/// <item>For a PATCH, the <c>application/merge-patch+json</c> body (RFC 7396) in place of <c>application/json</c>.</item>
/// <item>For a rate-limited endpoint, the 429 problem and its <c>Retry-After</c>.</item>
/// </list>
/// </summary>
internal sealed class HttpContractOperationFilter : IOperationFilter
{
    private const string ProblemContentType = "application/problem+json";
    private const string MergePatchContentType = "application/merge-patch+json";

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        string method = context.ApiDescription.HttpMethod ?? "";
        bool versioned = context.ApiDescription.SupportedResponseTypes
            .Any(response => response.StatusCode is >= 200 and < 300 && response.Type?.IsAssignableTo(typeof(IVersioned)) == true);

        // Where IdempotencyFilter runs, its errors are documented.
        bool idempotent = context.ApiDescription.ActionDescriptor.EndpointMetadata
            .OfType<ErrorResponseMetadata>()
            .Any(error => error.Codes.Contains(new IdempotencyErrors.KeyReused().Code));

        if (idempotent)
            AddHeaderParameter(operation, IdempotencyFilter<object>.HeaderName,
                "Optional. A unique value, such as a UUID, that makes the request safe to retry: a retry with the same key and body within 24 hours gets the first response back, with Idempotent-Replayed: true, and changes nothing. 1 to 255 characters.");

        if (method == "PATCH")
            UseMergePatchBody(operation);

        if (method == "GET" && versioned)
        {
            AddHeaderParameter(operation, "If-None-Match", "Optional. The ETag of the copy you have: answered with 304 and no body when the resource hasn't changed.");
            operation.Responses ??= new OpenApiResponses();
            operation.Responses["304"] = new OpenApiResponse { Description = "Not modified: the copy whose ETag was sent in If-None-Match is current." };
        }

        if (context.ApiDescription.ActionDescriptor.EndpointMetadata.OfType<EnableRateLimitingAttribute>().Any())
            AddRateLimitedResponse(operation);

        foreach ((string status, IOpenApiResponse response) in operation.Responses ?? [])
        {
            if (response is not OpenApiResponse concrete)
                continue;

            concrete.Headers ??= new Dictionary<string, IOpenApiHeader>();
            concrete.Headers[ApiHeadersMiddleware.RequestIdHeader] = Header("The request's ID (its trace ID). The same as a problem's traceId: quote it when reporting a problem.");

            int code = int.Parse(status, CultureInfo.InvariantCulture);

            if (code == StatusCodes.Status201Created)
                concrete.Headers["Location"] = Header("The URL of the resource created.");

            if (code is >= 200 and < 300 && versioned)
                concrete.Headers["ETag"] = Header("The resource's version, a strong ETag such as \"3\". Send it in If-Match to update only this version, or in If-None-Match to read it only if it changed.");

            if (code is >= 200 and < 300 && idempotent)
                concrete.Headers[IdempotencyFilter<object>.ReplayedHeaderName] = Header("\"true\" when this response is a replay of the first one sent for the request's Idempotency-Key.");
        }
    }

    private static void AddHeaderParameter(OpenApiOperation operation, string name, string description)
    {
        operation.Parameters ??= new List<IOpenApiParameter>();

        if (operation.Parameters.Any(parameter => string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase) && parameter.In == ParameterLocation.Header))
            return;

        operation.Parameters.Add(new OpenApiParameter
        {
            Name = name,
            In = ParameterLocation.Header,
            Required = false,
            Description = description,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String },
        });
    }

    // The body binds from any JSON media type; documenting it as merge patch tells clients null clears a member.
    private static void UseMergePatchBody(OpenApiOperation operation)
    {
        if (operation.RequestBody is not OpenApiRequestBody { Content: { } content } || !content.Remove("application/json", out IOpenApiMediaType? json))
            return;

        content.Clear();
        content[MergePatchContentType] = json;
    }

    private static void AddRateLimitedResponse(OpenApiOperation operation)
    {
        operation.Responses ??= new OpenApiResponses();
        operation.Responses["429"] = new OpenApiResponse
        {
            Description = "RequestErrors.RateLimited",
            Headers = new Dictionary<string, IOpenApiHeader>
            {
                ["Retry-After"] = new OpenApiHeader { Description = "Seconds to wait before retrying.", Schema = new OpenApiSchema { Type = JsonSchemaType.Integer } },
            },
            Content = new Dictionary<string, IOpenApiMediaType>
            {
                [ProblemContentType] = new OpenApiMediaType { Schema = new OpenApiSchemaReference("ProblemDetails") },
            },
        };
    }

    private static OpenApiHeader Header(string description) =>
        new OpenApiHeader { Description = description, Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
}
