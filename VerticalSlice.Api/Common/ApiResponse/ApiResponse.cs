using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api;

public record ApiResponse<T> : IResult<T>
{
    [JsonPropertyName("success")] public bool Success { get; init; }
    [JsonPropertyName("data")] public T Data { get; init; }
    [JsonPropertyName("message")] public string Message { get; init; }
    [JsonPropertyName("errors")] public IEnumerable<string> Errors { get; init; }
    [JsonPropertyName("timestamp")] public DateTime Timestamp { get; init; }

    private protected int StatusCode { get; init; }

    /// <summary>Which fields are wrong, for a 400 or 409. Sent as ProblemDetails' <c>errors</c>.</summary>
    [JsonIgnore] public ValidationErrors? FieldErrors { get; init; }

    [JsonConstructor]
    public ApiResponse(
        bool success,
        T data,
        string message,
        IEnumerable<string> errors,
        DateTime timestamp)
    {
        Success = success;
        Data = data;
        Message = message;
        Errors = errors ?? [];
        Timestamp = timestamp;
        StatusCode = StatusCodes.Status200OK;
    }

    public ApiResponse(
        T data,
        int statusCode = StatusCodes.Status200OK,
        bool success = true,
        string message = "Request processed successfully.",
        IEnumerable<string>? errors = null)
    {
        Data = data;
        StatusCode = statusCode;
        Success = success;
        Message = message;
        Errors = errors ?? [];
        Timestamp = DateTime.UtcNow;
    }

    public virtual async Task ExecuteAsync(HttpContext httpContext)
    {
        if (!Success)
        {
            await WriteProblem(httpContext);
            return;
        }

        httpContext.Response.StatusCode = StatusCode;
        await httpContext.Response.WriteAsJsonAsync(this);
    }

    /// <summary>
    /// Every failure is <c>application/problem+json</c> (RFC 9457), so clients handle one error shape. The
    /// ApiResponse fields ride along as extensions, so code reading <c>success</c> and <c>message</c> keeps working.
    /// </summary>
    private protected Task WriteProblem(HttpContext httpContext)
    {
        ProblemDetails problem = FieldErrors is { } fieldErrors
            ? new HttpValidationProblemDetails(fieldErrors.ByField)
            : new ProblemDetails();

        problem.Status = StatusCode;
        problem.Detail = Message;
        problem.Extensions["success"] = false;
        problem.Extensions["message"] = Message;
        problem.Extensions["timestamp"] = Timestamp;

        // Messages without a field, from validators not yet moved to IValidatable.
        if (FieldErrors is null && Errors.Any())
            problem.Extensions["errors"] = Errors;

        return TypedResults.Problem(problem).ExecuteAsync(httpContext);
    }
}

public record PaginatedApiResponse<T> : ApiResponse<IEnumerable<T>> where T : class
{
    public PaginatedApiResponse(
        IEnumerable<T> data,
        string lastId,
        string nextId,
        int pageSize,
        int statusCode = StatusCodes.Status200OK,
        bool success = true,
        string message = "Request processed successfully.",
        IEnumerable<string>? errors = null)
        : base(data, statusCode, success, message, errors)
    {
        LastId = lastId;
        NextId = nextId;
        PageSize = pageSize;
    }

    [JsonPropertyName("lastId")] public string LastId { get; init; }
    [JsonPropertyName("nextId")] public string NextId { get; init; }
    [JsonPropertyName("pageSize")] public int PageSize { get; init; }

    public override async Task ExecuteAsync(HttpContext httpContext)
    {
        if (!Success)
        {
            await WriteProblem(httpContext);
            return;
        }

        httpContext.Response.StatusCode = StatusCode;
        await httpContext.Response.WriteAsJsonAsync(this);
    }
}
