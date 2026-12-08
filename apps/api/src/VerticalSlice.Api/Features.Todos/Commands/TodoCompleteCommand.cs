using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoCompleteOutcome = Outcome<
    TodoViewModel,
    TodoErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

[Authorize]
[FeatureFlag("Features.Todos.TodoComplete", FeatureKind.Operational)]
[ActionCommand(
    route: Routes.Todos.Complete,
    summary: "Complete a todo",
    description: "Marks a todo in one of the current user's organizations as completed and returns it. Completing a todo that's already completed succeeds and keeps its first completion time, so the call is safe to retry."
)]
public sealed record TodoCompleteCommand(
        [FromRoute] TodoId Id
    );

public sealed class TodoCompleteCommandHandler(
        IApplicationDbContext dbContext,
        IDateTimeService dateTime
    ) : IRequestHandler<TodoCompleteCommand, TodoCompleteOutcome>
{
    public async Task<TodoCompleteOutcome> HandleAsync(
        TodoCompleteCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext
            .GetQueryable<Todo>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new TodoErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is TodoErrors.NotFound)
            return error;

        (Todo completed, TodoErrors.AlreadyCompleted? completeError) = todo.Complete(dateTime.UtcNow);

        // The target state already holds: answer as a completion would, with nothing to save.
        if (completeError is TodoErrors.AlreadyCompleted)
            return todo.ToTodoViewModel();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return completed.ToTodoViewModel();
    }
}
