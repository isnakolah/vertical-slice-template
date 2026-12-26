using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.ViewModels;

namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoReopenOutcome = Outcome<
    TodoViewModel,
    TodoErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>Reopen a todo</summary>
/// <remarks>
/// Marks a completed todo in one of the current user's organizations as open again, clears its completion time and returns
/// it. Reopening a todo that's already open succeeds and changes nothing, so the call is safe to retry.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.Todos.Reopen, FeatureKind.Operational)]
[ActionCommand(Routes.Todos.Reopen)]
public sealed record TodoReopenCommand(
    [FromRoute] TodoId Id
) : IHasRequestPromises<TodoReopenCommand>
{
    public static void Promises(RequestPromises<TodoReopenCommand> it) => it
        .IsAbout<Todo>()
            .SeenBy(Audience.ItsMembers)
            .OthersGet<TodoErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers)
        .Does((todo, request, caller) => todo.Reopen())
            .SentAgain().ChangesNothing();
}

public sealed class TodoReopenCommandHandler(IApplicationDbContext dbContext) : IRequestHandler<TodoReopenCommand, TodoReopenOutcome>
{
    public async Task<TodoReopenOutcome> HandleAsync(TodoReopenCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext
            .GetQueryable<Todo>()
            .FirstOrErrorAsync(
                existing => existing.Id == request.Id,
                () => new TodoErrors.NotFound(request.Id),
                cancellationToken);

        if (error is TodoErrors.NotFound)
            return error;

        if (!todo.IsCompleted)
            return todo.ToTodoViewModel();

        todo.Reopen();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<TodoReopenOutcome>();

        return todo.ToTodoViewModel();
    }
}
