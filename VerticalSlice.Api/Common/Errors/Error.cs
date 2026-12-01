namespace VerticalSlice.Api;

// Two levels of closed hierarchy give two levels of exhaustiveness:
//
//   Error                        closed: the KINDS below are its only direct children
//   ├── ValidationError          closed: 400, carries the offending field, if there is one
//   ├── UnauthorizedError        closed: 401
//   ├── ForbiddenError           closed: 403
//   ├── NotFoundError            closed: 404
//   ├── ConflictError            closed: 409
//   └── UnexpectedError          closed: 500, a failure the client can't fix; its message never says why
//         └── sealed records     one per specific failure, nested in the feature's XxxErrors class
//
// A switch over Error that names every kind needs no discard (OutcomeHttpExtensions.ToStatusCode does this).
// A switch over one operation's Errors<...> union that names every specific error needs no discard either.
// Add a kind, or add an error to an operation, and every switch that ignores it fails with CS8509.
//
// `closed` also means only this assembly can derive (CS9382 elsewhere) and the kinds can't be instantiated
// (CS0144), so every error in the system is one of the sealed leaves. Add a kind only for a distinct HTTP status.

/// <summary>An expected failure. Returned as a value, never thrown.</summary>
/// <param name="Code">Stable, machine-readable code, such as <c>todo.already_completed</c>.</param>
/// <param name="Message">Human-readable description, safe to show to the client.</param>
public closed record Error(string Code, string Message);

/// <summary>Input that is malformed or breaks a rule about its shape.</summary>
/// <param name="Field">camelCase JSON path of the offending field, such as <c>todo.title</c>; null when the problem isn't one field's.</param>
public closed record ValidationError(string Code, string Message, string? Field = null) : Error(Code, Message);

/// <summary>The caller couldn't be authenticated, such as a wrong password or an expired token.</summary>
public closed record UnauthorizedError(string Code, string Message) : Error(Code, Message);

/// <summary>The caller is known but may not do this, such as a feature that's switched off for them.</summary>
public closed record ForbiddenError(string Code, string Message) : Error(Code, Message);

/// <summary>The requested resource does not exist, or the caller can't see it.</summary>
public closed record NotFoundError(string Code, string Message) : Error(Code, Message);

/// <summary>The request conflicts with the resource's current state.</summary>
public closed record ConflictError(string Code, string Message) : Error(Code, Message);

/// <summary>
/// Something failed that the client can't fix, such as a database that refused a save for a reason it can't act on.
/// The message is general on purpose: what went wrong is logged, never sent.
/// </summary>
public closed record UnexpectedError(string Code, string Message) : Error(Code, Message);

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
    ValidationErrors FieldErrors { get; }
}
