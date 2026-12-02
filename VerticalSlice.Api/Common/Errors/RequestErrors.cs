namespace VerticalSlice.Api;

/// <summary>Requests that can't be handled as sent: they break their rules, can't be read, or aren't allowed right now.</summary>
public static class RequestErrors
{
    /// <summary>The request breaks its rules (<see cref="IValidatable"/>); every field at fault is named.</summary>
    public sealed record Invalid(ValidationErrors FieldErrors)
        : ValidationError("request.invalid", "One or more validation errors occurred."), IHasFieldErrors;

    /// <summary>
    /// A value couldn't be read into its type, such as an ID that isn't in the ID format. Reported by
    /// <see cref="HttpExceptionAdapter"/> from ASP.NET's binding failure, without echoing what was sent.
    /// </summary>
    /// <param name="Field">The parameter that couldn't be read, when ASP.NET says which.</param>
    public sealed record Malformed(string? Field)
        : ValidationError("request.malformed", "A value in the request isn't in the expected format.", Field);

    /// <summary>The body isn't JSON (<c>application/json</c>, or <c>application/merge-patch+json</c> for a PATCH).</summary>
    public sealed record UnsupportedMediaType()
        : UnsupportedMediaTypeError("request.unsupported_media_type", "The request body must be JSON: send Content-Type application/json, or application/merge-patch+json for PATCH.");

    /// <summary>
    /// The request has no valid access token: none was sent, or it's expired, altered or for another audience. Sign in,
    /// or refresh the token, and resend with <c>Authorization: Bearer &lt;token&gt;</c>.
    /// </summary>
    public sealed record Unauthenticated()
        : UnauthorizedError("request.unauthenticated", "A valid access token is required. Sign in and send it as a Bearer token.");

    /// <summary>The caller is signed in but their role doesn't allow this request.</summary>
    public sealed record Forbidden()
        : ForbiddenError("request.forbidden", "You don't have permission to do this.");

    /// <summary>
    /// The query string names a parameter the endpoint doesn't take, such as a misspelled filter. Rejected rather than
    /// ignored, so a typo can't silently widen a list. Each unknown parameter is named in <c>errors</c>.
    /// </summary>
    public sealed record UnknownParameters(ValidationErrors FieldErrors)
        : ValidationError("request.unknown_parameter", "The request has query parameters this endpoint doesn't take."), IHasFieldErrors;

    /// <summary>
    /// <c>If-Match</c> names a version the resource no longer has: someone changed it after the client read it. Read
    /// the resource again, reapply the change, and resend with the new <c>ETag</c>.
    /// </summary>
    public sealed record PreconditionFailed()
        : PreconditionFailedError("request.precondition_failed", "The resource has changed since it was read. Read it again and retry with its current ETag.");

    /// <summary>
    /// No endpoint has the request's path. Answered by routing, before any endpoint runs, through
    /// <see cref="StatusCodeProblems"/>; a missing resource on a real path is that feature's own not-found error.
    /// </summary>
    public sealed record RouteNotFound()
        : NotFoundError("request.route_not_found", "No endpoint has this path. Check the URL against the API's OpenAPI document.");

    /// <summary>The caller is over a rate limit. The response's <c>Retry-After</c> says how many seconds to wait.</summary>
    public sealed record RateLimited()
        : TooManyRequestsError("request.rate_limited", "Too many requests. Wait for the time in Retry-After, then retry.");
}
