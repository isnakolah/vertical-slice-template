using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoDeleteOutcome = Outcome<
    Done,
    TodoErrors.NotFound,
    RequestErrors.PreconditionFailed,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed>;

/// <summary>Delete a todo</summary>
/// <remarks>
/// Soft-deletes a todo in one of the current user's organizations. A todo that's already deleted is a
/// <see cref="TodoErrors.NotFound">404</see>: a client retrying after a timeout should treat that as gone.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.Todos.Delete, FeatureKind.Operational)]
[DeleteCommand(Routes.Todos.Item)]
public sealed record TodoDeleteCommand(
        [FromRoute] TodoId Id,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    );

public sealed class TodoDeleteCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<TodoDeleteCommand, TodoDeleteOutcome>
{
    public async Task<TodoDeleteOutcome> HandleAsync(TodoDeleteCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext
            .GetQueryable<Todo>()
            .FirstOrErrorAsync(existing => existing.Id == request.Id, () => new TodoErrors.NotFound(request.Id), cancellationToken);

        if (error is TodoErrors.NotFound)
            return error;

        RequestErrors.PreconditionFailed? stale = ETag.Check(request.IfMatch, todo.Version);

        if (stale is RequestErrors.PreconditionFailed)
            return stale;

        dbContext.Delete(todo);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Changed or deleted by someone else in between: say so rather than claim the delete.
                PersistenceErrors.Changed => new TodoErrors.NotFound(request.Id),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return Done.Value;
    }
}
