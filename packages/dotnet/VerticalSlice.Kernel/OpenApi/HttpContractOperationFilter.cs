using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Kernel;

/// <summary>
/// Documents the protocol every endpoint follows, which ASP.NET's own metadata leaves out of the OpenAPI document:
/// <list type="bullet">
/// <item>The access token, on the endpoints that need one and no others.</item>
/// <item>What each parameter is, under the camelCase name it's sent with.</item>
/// <item>An example of every request and success body (<see cref="ContractExamples"/>).</item>
/// <item><c>Request-Id</c> on every response (<see cref="ApiHeadersMiddleware"/>).</item>
/// <item><c>Location</c> on a 201, and <c>ETag</c> on any success whose body has a version (<see cref="IVersioned"/>).</item>
/// <item>For a GET of a versioned resource, <c>If-None-Match</c> and the 304 it can answer with.</item>
/// <item>For a POST or PATCH that takes one, the optional <c>Idempotency-Key</c> and the <c>Idempotent-Replayed</c> header on a replay
/// (<see cref="IdempotencyHeaders"/>).</item>
/// <item>For a rate-limited endpoint, the 429 problem and its <c>Retry-After</c>; and <c>Retry-After</c> on a 503.</item>
/// </list>
/// </summary>
internal sealed class HttpContractOperationFilter : IOperationFilter
{
    private const string ProblemContentType = "application/problem+json";

    // What a parameter means on every endpoint that has it. A feature's own has a <param> in the request's doc comment,
    // or a [Description], and either one wins over these.
    private static readonly Dictionary<string, string> SharedParameters = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cursor"] = "The previous page's nextCursor. Leave it out for the first page. Only valid with the same sort and filters.",
        ["limit"] = $"How many items a page holds: at least 1, {Paging.DefaultLimit} by default. More than {Paging.MaxLimit} is lowered to {Paging.MaxLimit}.",
        ["sort"] = "The field to sort by, with a leading '-' for descending. The endpoint's description lists the fields.",
        ["q"] = "Text to search for. The endpoint's description says what it matches.",
        ["If-Match"] = "Optional. The ETag of the version you read: the request is refused with 412 if the resource has changed since.",
    };

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        string method = context.ApiDescription.HttpMethod ?? "";
        bool versioned = context.ApiDescription.SupportedResponseTypes
            .Any(response => response.StatusCode is >= 200 and < 300 && response.Type?.IsAssignableTo(typeof(IVersioned)) == true);

        RequireToken(operation, context);
        DescribeParameters(operation, context);
        AddExamples(operation, context);

        // Where an idempotency filter runs, its errors are documented.
        bool idempotent = context.ApiDescription.ActionDescriptor.EndpointMetadata
            .OfType<ErrorResponseMetadata>()
            .Any(error => error.Codes.Contains(new IdempotencyErrors.KeyReused().Code));

        if (idempotent)
            AddHeaderParameter(operation, IdempotencyHeaders.Key,
                "Optional. A unique value, such as a UUID, that makes the request safe to retry: a retry with the same key and body within 24 hours gets the first response back, with Idempotent-Replayed: true, and changes nothing. 1 to 255 characters.");

        if (method == "GET" && versioned)
        {
            AddHeaderParameter(operation, "If-None-Match", "Optional. The ETag of the copy you have: answered with 304 and no body when the resource hasn't changed.");
            operation.Responses ??= new OpenApiResponses();
            operation.Responses["304"] = new OpenApiResponse { Description = "Not modified: the copy whose ETag was sent in If-None-Match is current." };
        }

        if (context.ApiDescription.ActionDescriptor.EndpointMetadata.OfType<EnableRateLimitingAttribute>().Any())
            AddRateLimitedResponse(operation, context);

        foreach ((string status, IOpenApiResponse response) in operation.Responses ?? [])
        {
            if (response is not OpenApiResponse concrete)
                continue;

            concrete.Headers ??= new Dictionary<string, IOpenApiHeader>();
            concrete.Headers[ApiHeadersMiddleware.RequestIdHeader] = Header("The request's ID (its trace ID). The same as a problem's traceId: quote it when reporting a problem.");

            int code = int.Parse(status, CultureInfo.InvariantCulture);

            if (code is StatusCodes.Status503ServiceUnavailable or StatusCodes.Status429TooManyRequests)
                concrete.Headers["Retry-After"] = RetryAfter();

            if (code == StatusCodes.Status201Created)
                concrete.Headers["Location"] = Header("The URL of the resource created.");

            if (code is >= 200 and < 300 && versioned)
                concrete.Headers["ETag"] = Header("The resource's version, a strong ETag such as \"3\". Send it in If-Match to update only this version, or in If-None-Match to read it only if it changed.");

            if (code is >= 200 and < 300 && idempotent)
                concrete.Headers[IdempotencyHeaders.Replayed] = Header("\"true\" when this response is a replay of the first one sent for the request's Idempotency-Key.");
        }
    }

    private static readonly ErrorResponseMetadata RateLimited = new ErrorResponseMetadata(
        StatusCodes.Status429TooManyRequests,
        "RequestErrors.RateLimited",
        [new RequestErrors.RateLimited().Code],
        HasFieldErrors: false) { Errors = [typeof(RequestErrors.RateLimited)] };

    private static void RequireToken(OpenApiOperation operation, OperationFilterContext context)
    {
        IList<object> metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;

        if (!metadata.OfType<IAuthorizeData>().Any() || metadata.OfType<IAllowAnonymous>().Any())
            return;

        operation.Security =
        [
            new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = [] },
        ];
    }

    private static void DescribeParameters(OpenApiOperation operation, OperationFilterContext context)
    {
        ISortKeys? sorts = SortKeysOfListRequest(context);

        foreach (OpenApiParameter parameter in (operation.Parameters ?? []).OfType<OpenApiParameter>())
        {
            // ASP.NET binds query names whatever their case, and reports them as the C# property is written.
            if (parameter.In == ParameterLocation.Query)
                parameter.Name = JsonNamingPolicy.CamelCase.ConvertName(parameter.Name!);

            string? own = OwnDescriptionOf(parameter, context);

            parameter.Description = own ?? SharedDescriptionOf(parameter, context) ?? parameter.Description;

            if (sorts is not null && parameter is { In: ParameterLocation.Query, Name: "sort" })
                DescribeSortParameter(parameter, sorts, own);
        }
    }

    // A list request declares its sorts once (IPagedRequest<TSelf, TRow>.Sorts): the document lists them and the default.
    private static ISortKeys? SortKeysOfListRequest(OperationFilterContext context)
    {
        Type? request = context.ApiDescription.ParameterDescriptions
            .Select(description => (description.ParameterDescriptor as IParameterInfoParameterDescriptor)?.ParameterInfo.Member.DeclaringType)
            .FirstOrDefault(type => type is not null && type.GetInterfaces().Any(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IPagedRequest<,>)));

        return request?.GetProperty("Sorts", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as ISortKeys;
    }

    private static void DescribeSortParameter(OpenApiParameter parameter, ISortKeys sorts, string? own)
    {
        string[] values = [.. sorts.Fields.SelectMany(field => new[] { field, "-" + field })];

        string fields = sorts.Fields.Count == 1
            ? sorts.Fields[0]
            : $"{string.Join(", ", sorts.Fields.Take(sorts.Fields.Count - 1))} or {sorts.Fields[^1]}";

        parameter.Description = own ?? $"The field to sort by: {fields}, with a leading '-' for descending. {sorts.DefaultSort} when left out.";
        parameter.Schema = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Enum = [.. values.Select(value => (JsonNode)JsonValue.Create(value))],
            Default = JsonValue.Create(sorts.DefaultSort),
        };
    }

    private static string? OwnDescriptionOf(OpenApiParameter parameter, OperationFilterContext context) =>
        context.ApiDescription.ActionDescriptor.EndpointMetadata
            .OfType<ParameterDescriptionMetadata>()
            .FirstOrDefault(described => string.Equals(described.Name, parameter.Name, StringComparison.OrdinalIgnoreCase))?.Description
        ?? context.ApiDescription.ParameterDescriptions
            .Where(description => string.Equals(description.Name, parameter.Name, StringComparison.OrdinalIgnoreCase))
            .Select(description => (description.ParameterDescriptor as IParameterInfoParameterDescriptor)?.ParameterInfo.GetCustomAttribute<DescriptionAttribute>()?.Description)
            .FirstOrDefault();

    private static string? SharedDescriptionOf(OpenApiParameter parameter, OperationFilterContext context)
    {
        if (SharedParameters.TryGetValue(parameter.Name!, out string? shared))
            return shared;

        if (parameter.In != ParameterLocation.Path || !parameter.Name!.EndsWith("id", StringComparison.OrdinalIgnoreCase))
            return null;

        // "{organizationId}" is the organization's; "{id}" is its collection's: /todos/{id} is a todo's.
        string owner = parameter.Name.Length > 2
            ? parameter.Name[..^2]
            : context.ApiDescription.RelativePath!.Split('/').TakeWhile(segment => segment != "{id}").Last().TrimEnd('s');

        return $"The {owner}'s ID, as the API sent it.";
    }

    private static void AddExamples(OpenApiOperation operation, OperationFilterContext context)
    {
        Type? body = context.ApiDescription.ParameterDescriptions.FirstOrDefault(parameter => parameter.Source.Id == "Body")?.Type;

        if (body is not null)
            foreach (OpenApiMediaType content in (operation.RequestBody?.Content?.Values ?? []).OfType<OpenApiMediaType>())
                content.Example = ContractExamples.Of(body);

        foreach (ApiResponseType success in context.ApiDescription.SupportedResponseTypes.Where(response => response.StatusCode is >= 200 and < 300 && response.Type is not null))
        {
            if (operation.Responses?.TryGetValue(success.StatusCode.ToString(CultureInfo.InvariantCulture), out IOpenApiResponse? response) != true)
                continue;

            foreach (OpenApiMediaType content in (response!.Content?.Values ?? []).OfType<OpenApiMediaType>())
                content.Example = ContractExamples.Of(success.Type!);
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

    private static void AddRateLimitedResponse(OpenApiOperation operation, OperationFilterContext context)
    {
        // A handler's own 429s (such as a sign-in locked for one account) are documented beside the rate limiter's.
        ErrorResponseMetadata[] handlers = context.ApiDescription.ActionDescriptor.EndpointMetadata
            .OfType<ErrorResponseMetadata>()
            .Where(error => error.StatusCode == StatusCodes.Status429TooManyRequests)
            .ToArray();

        ErrorResponseMetadata documented = handlers.Length == 0 ? RateLimited : RateLimited with
        {
            Description = string.Join(", ", [RateLimited.Description, .. handlers.Select(error => error.Description)]),
            Codes = [.. RateLimited.Codes, .. handlers.SelectMany(error => error.Codes)],
            Errors = [.. RateLimited.Errors, .. handlers.SelectMany(error => error.Errors)],
        };

        operation.Responses ??= new OpenApiResponses();
        operation.Responses["429"] = new OpenApiResponse
        {
            Description = documented.Description,
            Headers = new Dictionary<string, IOpenApiHeader>
            {
                ["Retry-After"] = RetryAfter(),
            },
            Content = new Dictionary<string, IOpenApiMediaType>
            {
                [ProblemContentType] = ErrorResponsesOperationFilter.ProblemContent(documented),
            },
        };
    }

    private static OpenApiHeader RetryAfter() =>
        new OpenApiHeader { Description = "Seconds to wait before retrying.", Schema = new OpenApiSchema { Type = JsonSchemaType.Integer } };

    private static OpenApiHeader Header(string description) =>
        new OpenApiHeader { Description = description, Schema = new OpenApiSchema { Type = JsonSchemaType.String } };
}
