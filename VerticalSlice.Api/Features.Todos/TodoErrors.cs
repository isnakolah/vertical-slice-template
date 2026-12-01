using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Features.Todos;

/// <summary>
/// Every expected failure of a Todos operation, one sealed record each. An operation lists the ones it can return
/// in its <c>Outcome&lt;...&gt;</c>; the kind each derives from decides the HTTP status (see Common/Errors).
/// </summary>
public static class TodoErrors
{
    private const string Prefix = "todo.";

    /// <summary>No todo has the ID, or it belongs to an organization the caller isn't in.</summary>
    public sealed record NotFound(TodoId Id)
        : NotFoundError(Prefix + "not_found", "Todo not found");

    /// <summary>The todo was completed before; completing it again would move its completion time.</summary>
    public sealed record AlreadyCompleted(TodoId Id, DateTime CompletedOn)
        : ConflictError(Prefix + "already_completed", $"The todo was already completed at {CompletedOn:O}.");
}
