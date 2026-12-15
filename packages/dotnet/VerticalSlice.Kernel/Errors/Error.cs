namespace VerticalSlice.Kernel;

// Two levels give two kinds of exhaustiveness:
//
//   Error                        closed: the KINDS below are its only direct children
//   ├── ValidationError          abstract: 400, carries the offending field, if there is one
//   ├── UnauthorizedError        abstract: 401
//   ├── ForbiddenError           abstract: 403
//   ├── NotFoundError            abstract: 404
//   ├── ConflictError            abstract: 409
//   ├── PreconditionFailedError  abstract: 412, an If-Match that no longer names the current version
//   ├── UnsupportedMediaTypeError abstract: 415, a body in a content type the endpoint doesn't read
//   ├── UnprocessableError       abstract: 422, a well-formed request that can't be applied as sent
//   ├── TooManyRequestsError     abstract: 429, the caller is over a rate limit
//   ├── UnavailableError         abstract: 503, a service the request needs is down; the same request can work later
//   └── UnexpectedError          abstract: 500, a failure the client can't fix; always sent as server.error
//         └── sealed records     one per specific failure, nested in the feature's XxxErrors class, in any app
//
// A switch over Error that names every kind needs no discard (OutcomeHttpExtensions.ToStatusCode does this).
// A switch over one operation's Errors<...> union that names every specific error needs no discard either.
// Add a kind, or add an error to an operation, and every switch that ignores it fails with CS8509.
//
// Error is `closed`: only this assembly can derive from it directly (CS9382 elsewhere), so the kinds are fixed here
// and each maps to one HTTP status. Add a kind only for a distinct status. The kinds are `abstract`, not `closed`,
// because the specific errors live in the apps, which are other assemblies: `closed` would let only the kernel
// declare them. Abstract still keeps a kind from being instantiated, so every error is one of the sealed leaves.

/// <summary>An expected failure. Returned as a value, never thrown.</summary>
/// <param name="Code">Stable, machine-readable code, such as <c>todo.not_found</c>.</param>
/// <param name="Message">What kind of failure this is, such as <c>Todo not found</c>: the problem's <c>title</c>. The same for every occurrence, so it never carries a value.</param>
public closed record Error(string Code, string Message)
{
    /// <summary>
    /// What went wrong this time and how to put it right, such as <c>No todo with id 'k5Yq2' exists in your
    /// organization.</c>: the problem's <c>detail</c>. Safe to show to the client. Every error overrides it
    /// (<c>ErrorTextTests</c>).
    /// </summary>
    public virtual string Detail => Message;
}

/// <summary>Input that is malformed or breaks a rule about its shape.</summary>
/// <inheritdoc cref="Error" path="/param"/>
/// <param name="Field">camelCase JSON path of the offending field, such as <c>todo.title</c>; null when the problem isn't one field's.</param>
public abstract record ValidationError(string Code, string Message, string? Field = null) : Error(Code, Message);

/// <summary>The caller couldn't be authenticated, such as a wrong password or an expired token.</summary>
/// <inheritdoc cref="Error" path="/param"/>
public abstract record UnauthorizedError(string Code, string Message) : Error(Code, Message);

/// <summary>The caller is known but may not do this, such as a feature that's switched off for them.</summary>
/// <inheritdoc cref="Error" path="/param"/>
public abstract record ForbiddenError(string Code, string Message) : Error(Code, Message);

/// <summary>The requested resource does not exist, or the caller can't see it.</summary>
/// <inheritdoc cref="Error" path="/param"/>
public abstract record NotFoundError(string Code, string Message) : Error(Code, Message);

/// <summary>The request conflicts with the resource's current state.</summary>
/// <inheritdoc cref="Error" path="/param"/>
public abstract record ConflictError(string Code, string Message) : Error(Code, Message);

/// <summary>The request was conditional (<c>If-Match</c>) and the resource has changed since the client read it.</summary>
/// <inheritdoc cref="Error" path="/param"/>
public abstract record PreconditionFailedError(string Code, string Message) : Error(Code, Message);

/// <summary>The body is in a content type the endpoint doesn't read, such as form data sent to a JSON endpoint.</summary>
/// <inheritdoc cref="Error" path="/param"/>
public abstract record UnsupportedMediaTypeError(string Code, string Message) : Error(Code, Message);

/// <summary>The request is well formed but can't be applied as sent, such as an idempotency key reused for another payload.</summary>
/// <inheritdoc cref="Error" path="/param"/>
public abstract record UnprocessableError(string Code, string Message) : Error(Code, Message);

/// <summary>The caller has sent too many requests; the response says when to retry.</summary>
/// <inheritdoc cref="Error" path="/param"/>
public abstract record TooManyRequestsError(string Code, string Message) : Error(Code, Message);

/// <summary>
/// A service the request depends on is down or not answering, and the same request can work later. The response's
/// <c>Retry-After</c> says when to try again.
/// </summary>
/// <inheritdoc cref="Error" path="/param"/>
/// <param name="Cause">What was thrown, for logs and traces only; null when nothing was.</param>
public abstract record UnavailableError(string Code, string Message, Exception? Cause = null) : Error(Code, Message);

/// <summary>
/// Something failed that the client can't fix, such as a database that refused a save for a reason it can't act on.
/// The client always gets <see cref="ServerErrors.Unexpected"/> (<c>server.error</c>) in its place;
/// <see cref="ServerErrorLoggingStep{TRequest, TResponse}"/> logs the specific code and the cause.
/// </summary>
/// <inheritdoc cref="Error" path="/param"/>
/// <param name="Cause">What was thrown, for logs and traces only; null when nothing was.</param>
public abstract record UnexpectedError(string Code, string Message, Exception? Cause = null) : Error(Code, Message);

/// <summary>
/// An error that names the fields at fault, sent in the problem's <c>errors</c>, such as a conflict that reports every
/// clash at once:
/// <code>
/// public sealed record ContactTaken(ValidationErrors FieldErrors)
///     : ConflictError("organization.contact_taken", "The request conflicts with existing data."), IHasFieldErrors;
/// </code>
/// </summary>
public interface IHasFieldErrors
{
    /// <summary>Gets the messages for each field at fault.</summary>
    ValidationErrors FieldErrors { get; }
}

/// <summary>
/// An error that says how long this caller must wait, sent as the response's <c>Retry-After</c> in whole seconds (at
/// least 1), such as a sign-in locked for the next few minutes:
/// <code>
/// public sealed record TooManyAttempts(TimeSpan RetryAfter)
///     : TooManyRequestsError("auth.too_many_attempts", "Too many sign-in attempts"), IHasRetryAfter;
/// </code>
/// </summary>
public interface IHasRetryAfter
{
    /// <summary>Gets how long to wait before trying again.</summary>
    TimeSpan RetryAfter { get; }
}
