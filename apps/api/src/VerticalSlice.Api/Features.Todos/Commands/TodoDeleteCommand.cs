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
    ) : IHasRequestPromises<TodoDeleteCommand>
{
    public static void Promises(RequestPromises<TodoDeleteCommand> it) => it
        .IsAbout<Todo>()
            .SeenBy(Audience.ItsMembers)
            .OthersGet<TodoErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers)
        .Deletes()
            .Afterwards<Queries.TodoGetByIdQuery>().Gets<TodoErrors.NotFound>();
}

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

        if (saveError is { } failed)
            return failed
                .Replace((PersistenceErrors.Changed changed) => new TodoErrors.NotFound(request.Id))
                .PassOn<TodoDeleteOutcome>();

        return Done.Value;
    }
}
