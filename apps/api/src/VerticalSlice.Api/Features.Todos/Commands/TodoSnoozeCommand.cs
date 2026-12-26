using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.ViewModels;

namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoSnoozeOutcome = Outcome<
    TodoViewModel,
    TodoErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>Snooze a todo</summary>
/// <remarks>
/// Puts an open todo in one of the current user's organizations off until tomorrow in UTC and returns it, whether it's
/// overdue, due today or has no <see cref="TodoViewModel.DueDate"/>. Snoozing a completed todo, or one that's already due
/// after today, succeeds and changes nothing.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.Todos.Snooze, FeatureKind.Operational)]
[ActionCommand(Routes.Todos.Snooze)]
public sealed record TodoSnoozeCommand(
    [FromRoute] TodoId Id
) : IHasRequestPromises<TodoSnoozeCommand>
{
    public static void Promises(RequestPromises<TodoSnoozeCommand> it) => it
        .IsAbout<Todo>()
            .SeenBy(Audience.ItsMembers)
            .OthersGet<TodoErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers)
        .Does((todo, request, caller) => todo.Snooze(DateOnly.FromDateTime(caller.Now)))
            .SentAgain().ChangesNothing();
}

public sealed class TodoSnoozeCommandHandler(
        IApplicationDbContext dbContext,
        IDateTimeService dateTime
    ) : IRequestHandler<TodoSnoozeCommand, TodoSnoozeOutcome>
{
    public async Task<TodoSnoozeOutcome> HandleAsync(TodoSnoozeCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext
            .GetQueryable<Todo>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new TodoErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is TodoErrors.NotFound)
            return error;

        todo.Snooze(DateOnly.FromDateTime(dateTime.UtcNow));

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<TodoSnoozeOutcome>();

        return todo.ToTodoViewModel();
    }
}
