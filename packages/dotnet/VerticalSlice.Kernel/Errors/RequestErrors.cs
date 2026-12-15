namespace VerticalSlice.Kernel;

/// <summary>Requests that can't be handled as sent: they break their rules, can't be read, or aren't allowed right now.</summary>
public static class RequestErrors
{
    /// <summary>
    /// The request breaks its rules (<see cref="IValidatable"/>), or its query string names a parameter the endpoint
    /// doesn't take (<see cref="UnknownQueryParametersFilter{TRequest}"/>). Every field at fault is named.
    /// </summary>
    /// <param name="FieldErrors">The messages for each field at fault.</param>
    public sealed record Invalid(ValidationErrors FieldErrors)
        : ValidationError("request.invalid", "The request is invalid"), IHasFieldErrors
    {
        public override string Detail => FieldErrors.Summary("invalid", "Correct");
    }

    /// <summary>
    /// A value couldn't be read into its type, such as an ID that isn't in the ID format. Reported by
    /// <see cref="HttpExceptionAdapter"/> from ASP.NET's binding failure, without echoing what was sent.
    /// </summary>
    /// <param name="Field">The parameter that couldn't be read, when ASP.NET says which.</param>
    public sealed record Malformed(string? Field)
        : ValidationError("request.malformed", "The request couldn't be read", Field)
    {
        public override string Detail => Field is null
            ? "The body isn't valid JSON, or a value in it has the wrong type. Check it against the API's OpenAPI document."
            : $"'{Field}' isn't in the expected format. Check it against the API's OpenAPI document.";
    }

    /// <summary>The body isn't in the content type the endpoint reads: JSON, or JSON Merge Patch for a PATCH.</summary>
    /// <param name="Expected">The content type to send instead, from <see cref="RequestContentTypes.For"/>.</param>
    public sealed record UnsupportedMediaType(string Expected)
        : UnsupportedMediaTypeError("request.unsupported_media_type", "Unsupported content type")
    {
        public override string Detail => $"This endpoint reads {Expected}. Send the body in that format, with Content-Type: {Expected}.";
    }

    /// <summary>
    /// The request has no valid access token: none was sent, or it's expired, altered or for another audience. Sign in,
    /// or refresh the token, and resend with <c>Authorization: Bearer &lt;token&gt;</c>.
    /// </summary>
    public sealed record Unauthenticated()
        : UnauthorizedError("request.unauthenticated", "Authentication required")
    {
        public override string Detail => "The access token is missing, expired or invalid. Sign in or refresh it, and send it as Authorization: Bearer <token>.";
    }

    /// <summary>The caller is signed in but their role doesn't allow this request.</summary>
    public sealed record Forbidden()
        : ForbiddenError("request.forbidden", "Permission denied")
    {
        public override string Detail => "Your account doesn't have permission to do this. Ask an admin to do it, or to give you the role it needs.";
    }

    /// <summary>
    /// <c>If-Match</c> names a version the resource no longer has: someone changed it after the client read it. Read
    /// the resource again, reapply the change, and resend with the new <c>ETag</c>.
    /// </summary>
    public sealed record PreconditionFailed()
        : PreconditionFailedError("request.precondition_failed", "The resource has changed")
    {
        public override string Detail => "The resource has a newer version than the one in If-Match. Read it again, reapply your change, and resend with its current ETag.";
    }

    /// <summary>
    /// No endpoint has the request's path. Answered by routing, before any endpoint runs, through
    /// <see cref="StatusCodeProblems"/>; a missing resource on a real path is that feature's own not-found error.
    /// </summary>
    public sealed record RouteNotFound()
        : NotFoundError("request.route_not_found", "No such endpoint")
    {
        public override string Detail => "No endpoint has this path. Check the URL against the API's OpenAPI document.";
    }

    /// <summary>The caller is over a rate limit. The response's <c>Retry-After</c> says how many seconds to wait.</summary>
    public sealed record RateLimited()
        : TooManyRequestsError("request.rate_limited", "Too many requests")
    {
        public override string Detail => "You've sent too many requests. Wait for the number of seconds in Retry-After, then retry.";
    }
}
