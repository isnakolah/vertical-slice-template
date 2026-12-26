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

/// <summary>Complete a todo</summary>
/// <remarks>
/// Marks a todo in one of the current user's organizations as completed and returns it. Completing a todo that's already
/// completed succeeds and keeps its first completion time, so the call is safe to retry.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.Todos.Complete, FeatureKind.Operational)]
[ActionCommand(Routes.Todos.Complete)]
public sealed record TodoCompleteCommand(
        [FromRoute] TodoId Id
    ) : IHasRequestPromises<TodoCompleteCommand>
{
    public static void Promises(RequestPromises<TodoCompleteCommand> it) => it
        .IsAbout<Todo>()
            .SeenBy(Audience.ItsMembers)
            .OthersGet<TodoErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers)
        .Does((todo, request, caller) => todo.Complete(caller.Now))
            .SentAgain().ChangesNothing();
}

public sealed class TodoCompleteCommandHandler(
        IApplicationDbContext dbContext,
        IDateTimeService dateTime
    ) : IRequestHandler<TodoCompleteCommand, TodoCompleteOutcome>
{
    public async Task<TodoCompleteOutcome> HandleAsync(TodoCompleteCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext
            .GetQueryable<Todo>()
            .FirstOrErrorAsync(
                predicate: t => t.Id == request.Id,
                onMissing: () => new TodoErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is TodoErrors.NotFound)
            return error;

        // Idempotent: a completed todo keeps its first completion time, and the save writes nothing.
        todo.Complete(dateTime.UtcNow);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<TodoCompleteOutcome>();

        return todo.ToTodoViewModel();
    }
}
