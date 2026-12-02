using System.Diagnostics;
using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.RateLimiting;

namespace VerticalSlice.Api;

/// <summary>
/// The headers every response carries:
/// <list type="bullet">
/// <item><c>Request-Id</c>: the W3C trace ID (32 hex digits), the same value as a problem's <c>traceId</c>, so a client
/// can quote one ID for any response and it finds the request's logs and traces.</item>
/// <item><c>Cache-Control: no-store</c>, unless the endpoint set its own: API responses are per caller.</item>
/// <item><c>X-Content-Type-Options: nosniff</c>.</item>
/// </list>
/// </summary>
public sealed class ApiHeadersMiddleware(RequestDelegate next)
{
    public const string RequestIdHeader = "Request-Id";
    private const string ItemKey = "VerticalSlice.RequestId";

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        string requestId = RequestIdOf(context);

        context.Response.OnStarting(() =>
        {
            IHeaderDictionary headers = context.Response.Headers;
            headers[RequestIdHeader] = requestId;
            headers.XContentTypeOptions = "nosniff";

            if (string.IsNullOrEmpty(headers.CacheControl))
                headers.CacheControl = "no-store";

            return Task.CompletedTask;
        });

        return next(context);
    }

    /// <summary>The request's ID: its trace ID when it's traced, otherwise ASP.NET's own identifier. Fixed per request.</summary>
    public static string RequestIdOf(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Items.TryGetValue(ItemKey, out object? existing) && existing is string known)
            return known;

        string id = Activity.Current is { } activity && activity.TraceId != default
            ? activity.TraceId.ToHexString()
            : context.TraceIdentifier;

        context.Items[ItemKey] = id;

        return id;
    }
}

/// <summary>How every problem response (RFC 9457) is completed, whoever wrote it.</summary>
public static class ProblemDetailsConventions
{
    /// <summary>The configuration key for the base of every problem's <c>type</c> URI, such as <c>https://api.example.com</c>.</summary>
    public const string TypeBaseUriKey = "ProblemDetails:TypeBaseUri";

    /// <summary>
    /// Fills in what <see cref="OutcomeHttpExtensions.ToProblemDetails"/> leaves to the server: <c>type</c>, a URI per
    /// <c>code</c> under the configured base (relative, <c>/problems/{code}</c>, when none is set); <c>traceId</c>, equal
    /// to the <c>Request-Id</c> header; and on a 401, the <c>WWW-Authenticate: Bearer</c> challenge RFC 9110 requires.
    /// </summary>
    public static void Customize(ProblemDetailsContext context, string? typeBaseUri)
    {
        ArgumentNullException.ThrowIfNull(context);

        Microsoft.AspNetCore.Mvc.ProblemDetails problem = context.ProblemDetails;

        if (problem.Extensions.TryGetValue(OutcomeHttpExtensions.CodeExtension, out object? code) && code is string text)
            problem.Type = $"{typeBaseUri?.TrimEnd('/')}/problems/{text}";

        problem.Extensions["traceId"] = ApiHeadersMiddleware.RequestIdOf(context.HttpContext);

        if (problem.Status == StatusCodes.Status401Unauthorized && string.IsNullOrEmpty(context.HttpContext.Response.Headers.WWWAuthenticate))
            context.HttpContext.Response.Headers.WWWAuthenticate = "Bearer";
    }
}

/// <summary>
/// Problem bodies for what routing refuses before any endpoint runs, which ASP.NET answers with a status and no body:
/// no endpoint has the path (404, <see cref="RequestErrors.RouteNotFound"/>), the body isn't JSON (415,
/// <see cref="RequestErrors.UnsupportedMediaType"/>, from the endpoint's accepted content types), or no endpoint on the
/// path takes the method (405, with routing's <c>Allow</c> header). So every error response is problem+json with a
/// <c>code</c>, whoever answered it. Registered with <c>UseStatusCodePages</c>, which only calls it for a 4xx or 5xx
/// that has no body yet.
/// </summary>
public static class StatusCodeProblems
{
    public const string MethodNotAllowedCode = "request.method_not_allowed";

    public static Task WriteAsync(StatusCodeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        HttpContext http = context.HttpContext;

        Microsoft.AspNetCore.Mvc.ProblemDetails? problem = http.Response.StatusCode switch
        {
            StatusCodes.Status404NotFound => new RequestErrors.RouteNotFound().ToProblemDetails(),
            StatusCodes.Status415UnsupportedMediaType => new RequestErrors.UnsupportedMediaType().ToProblemDetails(),
            // Not an Error: no handler can return it, only routing answers it.
            StatusCodes.Status405MethodNotAllowed => MethodNotAllowed(),
            _ => null,
        };

        return problem is null
            ? Task.CompletedTask
            : http.RequestServices.GetRequiredService<IProblemDetailsService>()
                .WriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem })
                .AsTask();
    }

    private static Microsoft.AspNetCore.Mvc.ProblemDetails MethodNotAllowed()
    {
        const string message = "This path doesn't take this method. The Allow header lists the ones it takes.";

        return new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = StatusCodes.Status405MethodNotAllowed,
            Title = message,
            Detail = message,
            Extensions = { [OutcomeHttpExtensions.CodeExtension] = MethodNotAllowedCode },
        };
    }
}

/// <summary>How a request over a rate limit is answered: 429, <c>Retry-After</c> in seconds, and a problem body.</summary>
public static class RateLimitConventions
{
    /// <summary>
    /// The partition a request counts against: the signed-in user, so callers behind one NAT don't throttle each other,
    /// or the client's IP for anonymous requests such as sign-in and registration. Null when neither is known, as for
    /// an in-process test client, which then isn't limited.
    /// </summary>
    public static string? PartitionOf(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        string? user = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        string? ip = context.Connection.RemoteIpAddress?.ToString();

        return user is not null ? "user:" + user
            : ip is not null ? "ip:" + ip
            : null;
    }

    public static async ValueTask OnRejected(OnRejectedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        TimeSpan retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan wait) ? wait : TimeSpan.FromSeconds(1);
        int seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));

        context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        await new RequestErrors.RateLimited().ToProblem().ExecuteAsync(context.HttpContext);
    }
}
