using System.Diagnostics;
using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace VerticalSlice.Kernel;

/// <summary>
/// The headers every response carries:
/// <list type="bullet">
/// <item><c>Request-Id</c>: the W3C trace ID (32 hex digits), the same value as a problem's <c>traceId</c>, so a client
/// can quote one ID for any response and it finds the request's logs and traces.</item>
/// <item><c>Cache-Control: no-store</c>, unless the endpoint set its own: API responses are per caller.</item>
/// <item><c>X-Content-Type-Options: nosniff</c>.</item>
/// </list>
/// </summary>
/// <param name="next">The next middleware in the pipeline.</param>
public sealed class ApiHeadersMiddleware(RequestDelegate next)
{
    /// <summary>The response header that carries the request's ID.</summary>
    public const string RequestIdHeader = "Request-Id";
    private const string ItemKey = "VerticalSlice.RequestId";

    /// <summary>Adds the headers just before the response starts, then runs the rest of the app. ASP.NET calls it.</summary>
    /// <param name="context">The request being answered.</param>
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
    /// <param name="context">The request's context.</param>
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

    /// <summary>The <c>Retry-After</c> sent with a 503: long enough for a blip to pass, short enough for a person to wait.</summary>
    public const int UnavailableRetryAfterSeconds = 30;

    /// <summary>
    /// Fills in what <see cref="OutcomeHttpExtensions.ToProblemDetails"/> leaves to the server: <c>type</c>, a URI per
    /// <c>code</c> under the configured base (relative, <c>/problems/{code}</c>, when none is set); <c>traceId</c>, equal
    /// to the <c>Request-Id</c> header; on a 401, the <c>WWW-Authenticate: Bearer</c> challenge RFC 9110 requires; and on
    /// a 503, <c>Retry-After</c> (<see cref="UnavailableRetryAfterSeconds"/>).
    /// </summary>
    /// <param name="context">The problem to complete, and its request.</param>
    /// <param name="typeBaseUri">The base of each <c>type</c> URI, or null for relative URIs.</param>
    public static void Customize(ProblemDetailsContext context, string? typeBaseUri)
    {
        ArgumentNullException.ThrowIfNull(context);

        Microsoft.AspNetCore.Mvc.ProblemDetails problem = context.ProblemDetails;

        if (problem.Extensions.TryGetValue(OutcomeHttpExtensions.CodeExtension, out object? code) && code is string text)
            problem.Type = $"{typeBaseUri?.TrimEnd('/')}/problems/{text}";

        problem.Extensions["traceId"] = ApiHeadersMiddleware.RequestIdOf(context.HttpContext);

        if (problem.Status == StatusCodes.Status401Unauthorized && string.IsNullOrEmpty(context.HttpContext.Response.Headers.WWWAuthenticate))
            context.HttpContext.Response.Headers.WWWAuthenticate = "Bearer";

        if (problem.Status == StatusCodes.Status503ServiceUnavailable)
            context.HttpContext.Response.Headers.RetryAfter = UnavailableRetryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        // An error that knows its own wait (IHasRetryAfter): a header, not a member of the body.
        if (problem.Extensions.Remove(OutcomeHttpExtensions.RetryAfterExtension, out object? seconds) && seconds is int wait)
            context.HttpContext.Response.Headers.RetryAfter = wait.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Problem bodies for what routing refuses before any endpoint runs, which ASP.NET answers with a status and no body:
/// no endpoint has the path (404, <see cref="RequestErrors.RouteNotFound"/>), the body isn't JSON (415,
/// <see cref="RequestErrors.UnsupportedMediaType"/>, from the endpoint's accepted content types), no endpoint on the
/// path takes the method (405, with routing's <c>Allow</c> header), or the client takes no JSON
/// (406, <see cref="AcceptMiddleware"/>). So every error response is problem+json with a
/// <c>code</c>, whoever answered it. Registered with <c>UseStatusCodePages</c>, which only calls it for a 4xx or 5xx
/// that has no body yet.
/// </summary>
public static class StatusCodeProblems
{
    /// <summary>The <c>code</c> of a 405: the path exists, but not with this method.</summary>
    public const string MethodNotAllowedCode = "request.method_not_allowed";

    /// <summary>The <c>code</c> of a 406: the client's <c>Accept</c> rules out JSON.</summary>
    public const string NotAcceptableCode = "request.not_acceptable";

    /// <summary>Writes the problem body for a response that has none. Pass it to <c>UseStatusCodePages</c>.</summary>
    /// <param name="context">The context of the response to complete.</param>
    public static Task WriteAsync(StatusCodeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        HttpContext http = context.HttpContext;

        Microsoft.AspNetCore.Mvc.ProblemDetails? problem = http.Response.StatusCode switch
        {
            StatusCodes.Status404NotFound => new RequestErrors.RouteNotFound().ToProblemDetails(),
            StatusCodes.Status415UnsupportedMediaType => UnsupportedMediaType(http),
            // Not Errors: no handler can return them, only routing and AcceptMiddleware answer with them.
            StatusCodes.Status405MethodNotAllowed => MethodNotAllowed(),
            StatusCodes.Status406NotAcceptable => NotAcceptable(),
            _ => null,
        };

        return problem is null
            ? Task.CompletedTask
            : http.RequestServices.GetRequiredService<IProblemDetailsService>()
                .WriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem })
                .AsTask();
    }

    // A PATCH's 415 also says what to send in Accept-Patch (RFC 5789).
    private static Microsoft.AspNetCore.Mvc.ProblemDetails UnsupportedMediaType(HttpContext http)
    {
        string expected = RequestContentTypes.For(http.Request.Method);

        if (HttpMethods.IsPatch(http.Request.Method))
            http.Response.Headers[RequestContentTypes.AcceptPatchHeader] = expected;

        return new RequestErrors.UnsupportedMediaType(expected).ToProblemDetails();
    }

    private static Microsoft.AspNetCore.Mvc.ProblemDetails NotAcceptable() => new Microsoft.AspNetCore.Mvc.ProblemDetails
    {
        Status = StatusCodes.Status406NotAcceptable,
        Title = "Not acceptable",
        Detail = $"The API only sends JSON. Send Accept: {RequestContentTypes.Json}, or leave Accept out.",
        Extensions = { [OutcomeHttpExtensions.CodeExtension] = NotAcceptableCode },
    };

    private static Microsoft.AspNetCore.Mvc.ProblemDetails MethodNotAllowed()
    {
        return new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = StatusCodes.Status405MethodNotAllowed,
            Title = "Method not allowed",
            Detail = "This path doesn't take this method. Use one of the methods in the Allow header.",
            Extensions = { [OutcomeHttpExtensions.CodeExtension] = MethodNotAllowedCode },
        };
    }
}

/// <summary>
/// Answers 406 when <c>Accept</c> rules out JSON, the only thing the API sends, such as <c>Accept: application/xml</c>.
/// Without it the client would get JSON it said it can't read. No <c>Accept</c> means anything will do.
/// </summary>
/// <param name="next">The next middleware in the pipeline.</param>
public sealed class AcceptMiddleware(RequestDelegate next)
{
    /// <summary>Refuses an <c>/api</c> request that doesn't accept JSON, or runs the next middleware.</summary>
    /// <param name="context">The request's context.</param>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        bool takesJson = TakesJson(context.Request);

        // Decided here, once. ASP.NET's problem writer reads Accept too and throws when nothing in it matches, which
        // would turn this 406, or any problem written later, into a 500.
        context.Request.Headers.Remove(HeaderNames.Accept);

        // Only the API's own paths are part of the contract, not the health check.
        if (takesJson || !context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            return next(context);

        // UseStatusCodePages writes the problem.
        context.Response.StatusCode = StatusCodes.Status406NotAcceptable;

        return Task.CompletedTask;
    }

    private static bool TakesJson(HttpRequest request)
    {
        // One that can't be read is treated as absent, as RFC 9110 allows.
        if (!MediaTypeHeaderValue.TryParseList(request.Headers.Accept, out IList<MediaTypeHeaderValue>? accepted) || accepted.Count == 0)
            return true;

        // The most specific range that covers JSON decides, so "application/json;q=0, */*" refuses it: q=0 means "not this".
        // Parameters aren't compared, because "application/json; charset=utf-8" is JSON too.
        MediaTypeHeaderValue? deciding = accepted.FirstOrDefault(range => range.MediaType.Equals(RequestContentTypes.Json, StringComparison.OrdinalIgnoreCase))
            ?? accepted.FirstOrDefault(range => range.MediaType.Equals("application/*", StringComparison.OrdinalIgnoreCase))
            ?? accepted.FirstOrDefault(range => range.MatchesAllTypes);

        return deciding != null && deciding.Quality != 0;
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
    /// <param name="context">The request's context, after authentication.</param>
    public static string? PartitionOf(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        string? user = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        string? ip = context.Connection.RemoteIpAddress?.ToString();

        return user is not null ? "user:" + user
            : ip is not null ? "ip:" + ip
            : null;
    }

    /// <summary>Answers a request over its limit. Set it as the rate limiter's <c>OnRejected</c>.</summary>
    /// <param name="context">The context of the rejected request.</param>
    /// <param name="cancellationToken">A cancellation token. Not used.</param>
    public static async ValueTask OnRejected(OnRejectedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        TimeSpan retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan wait) ? wait : TimeSpan.FromSeconds(1);
        int seconds = OutcomeHttpExtensions.RetryAfterSeconds(retryAfter);

        context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        await new RequestErrors.RateLimited().ToProblem().ExecuteAsync(context.HttpContext);
    }
}
