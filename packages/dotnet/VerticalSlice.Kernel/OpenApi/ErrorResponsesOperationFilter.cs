using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Kernel;

/// <summary>
/// Documents each problem response of an endpoint that returns an <c>Outcome&lt;...&gt;</c> exactly as it's written:
/// described by the errors that produce it (<c>TodoErrors.NotFound</c>), with a schema whose <c>code</c> lists only
/// the codes that status can carry, from the <see cref="ErrorResponseMetadata"/> that
/// <see cref="OutcomeHttpExtensions.ProducesErrors{TOutcome}"/> adds. An error a handler swaps in for another (a
/// save's <c>Changed</c> answered as <c>TodoErrors.NotFound</c>) is documented as what's sent, because the outcome
/// lists what the handler returns, not what it received.
/// </summary>
internal sealed class ErrorResponsesOperationFilter : IOperationFilter
{
    private const string ProblemContentType = "application/problem+json";

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (operation.Responses is null)
            return;

        foreach (ErrorResponseMetadata error in context.ApiDescription.ActionDescriptor.EndpointMetadata.OfType<ErrorResponseMetadata>())
        {
            if (!operation.Responses.TryGetValue(error.StatusCode.ToString(CultureInfo.InvariantCulture), out IOpenApiResponse? response)
                || response is not OpenApiResponse concrete)
                continue;

            concrete.Description = error.Description;
            concrete.Content ??= new Dictionary<string, IOpenApiMediaType>();
            concrete.Content[ProblemContentType] = ProblemContent(error);
        }
    }

    /// <summary>An error response's body: its schema, and an example of each problem it can be, by code.</summary>
    internal static OpenApiMediaType ProblemContent(ErrorResponseMetadata error) => new OpenApiMediaType
    {
        Schema = ProblemSchema(error),
        Examples = error.Errors
            .Select(ProblemExamples.Of)
            .DistinctBy(problem => problem.Code)
            .ToDictionary(problem => problem.Code, problem => (IOpenApiExample)new OpenApiExample { Summary = problem.Title, Value = problem.Body }),
    };

    // What OutcomeHttpExtensions.ToProblemDetails writes, field for field.
    private static OpenApiSchema ProblemSchema(ErrorResponseMetadata error)
    {
        Dictionary<string, IOpenApiSchema> properties = new Dictionary<string, IOpenApiSchema>
        {
            ["type"] = Text("A URI for the error, `{base}/problems/{code}`: a page about it when the base is configured."),
            ["title"] = Text("What kind of error this is, for people. The same every time; branch on code instead."),
            ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Enum = [JsonValue.Create(error.StatusCode)] },
            ["detail"] = Text("What went wrong this time and how to fix it, for people."),
            ["instance"] = Text(),
            ["code"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Description = "Which error this is; stable, for clients to branch on.",
                Enum = error.Codes.Select(code => (JsonNode)JsonValue.Create(code)).ToList(),
            },
            ["traceId"] = Text("The request's ID, the same as the Request-Id header: quote it when reporting a problem."),
        };

        List<string> required = ["type", "title", "status", "detail", "code", "traceId"];

        if (error.HasFieldErrors)
        {
            properties["errors"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Description = "Each field at fault, by its JSON name, with what's wrong with it.",
                AdditionalProperties = new OpenApiSchema { Type = JsonSchemaType.Array, Items = Text() },
            };
        }

        return new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Properties = properties,
            Required = required.ToHashSet(),
        };
    }

    private static OpenApiSchema Text(string? description = null) =>
        new OpenApiSchema { Type = JsonSchemaType.String, Description = description };
}
