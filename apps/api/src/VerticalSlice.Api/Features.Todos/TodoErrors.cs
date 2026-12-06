using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Features.Todos;

/// <summary>
/// Every expected failure of a Todos operation, one sealed record each. An operation lists the ones it can return
/// in its <c>Outcome&lt;...&gt;</c>; the kind each derives from decides the HTTP status (see VerticalSlice.Kernel/Errors).
/// </summary>
public static class TodoErrors
{
    private const string Prefix = "todo.";

    /// <summary>No todo has the ID, or it belongs to an organization the caller isn't in.</summary>
    public sealed record NotFound(TodoId Id)
        : NotFoundError(Prefix + "not_found", "Todo not found")
    {
        public override string Detail => $"No todo with id '{Id}' exists in your organization.";
    }

    /// <summary>
    /// The todo was completed before. <see cref="Todo.Complete"/> reports it so the first completion time is kept; the
    /// complete endpoint handles it as success, so a client that sends it twice gets the todo back both times.
    /// </summary>
    public sealed record AlreadyCompleted(TodoId Id, DateTime CompletedOn)
        : ConflictError(Prefix + "already_completed", "Todo already completed")
    {
        public override string Detail => $"The todo with id '{Id}' was already completed, so nothing changed.";
    }
}
