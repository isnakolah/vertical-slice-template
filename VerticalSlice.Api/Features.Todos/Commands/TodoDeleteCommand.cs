using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoDeleteOutcome = Outcome<
    Ok,
    TodoErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed>;

[Authorize]
[DeleteCommand(
    route: Routes.Todos.Delete,
    summary: "Delete a todo",
    description: "Soft-deletes a todo in one of the current user's organizations."
)]
public sealed record TodoDeleteCommand(
        [FromRoute] TodoId Id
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

        if (error is TodoErrors.NotFound) return error;

        dbContext.Delete(todo);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Deleted by someone else in between: gone either way, but say so rather than claim the delete.
                PersistenceErrors.Changed => new TodoErrors.NotFound(request.Id),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return TypedResults.Ok();
    }
}
