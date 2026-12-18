using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoUpdateOutcome = Outcome<
    TodoViewModel,
    TodoErrors.NotFound,
    RequestErrors.PreconditionFailed,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Replace a todo</summary>
/// <remarks>
/// Replaces the <see cref="TodoCreateDTO.Title"/> and <see cref="TodoCreateDTO.Notes"/> of a todo in one of the current
/// user's organizations. Send its ETag in <paramref name="IfMatch"/> to update only the version you read.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.Todos.Update, FeatureKind.Operational)]
[UpdateCommand(Routes.Todos.Item)]
public sealed record TodoUpdateCommand(
        [FromRoute] TodoId Id,
        [FromBody] TodoCreateDTO Todo,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : IValidatable, IHasRequestPromises<TodoUpdateCommand>
{
    public static void Promises(RequestPromises<TodoUpdateCommand> it) => it
        .IsAbout<Todo>().SeenBy(Audience.ItsMembers).OthersGet<TodoErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers)
        .Decides((todo, request, caller) => todo.Update(request.Todo.Title, request.Todo.Notes));

    // The body's rules come from TodoCreateDTO.
    public void Validate(Rules rules)
    {
        rules.For(Id).NotEmpty();
    }
}

public sealed class TodoUpdateCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<TodoUpdateCommand, TodoUpdateOutcome>
{
    public async Task<TodoUpdateOutcome> HandleAsync(TodoUpdateCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext
            .GetQueryable<Todo>()
            .FirstOrErrorAsync(existing => existing.Id == request.Id, () => new TodoErrors.NotFound(request.Id), cancellationToken);

        if (error is TodoErrors.NotFound)
            return error;

        RequestErrors.PreconditionFailed? stale = ETag.Check(request.IfMatch, todo.Version);

        if (stale is RequestErrors.PreconditionFailed)
            return stale;

        todo.Update(request.Todo.Title, request.Todo.Notes);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<TodoUpdateOutcome>();

        return todo.ToTodoViewModel();
    }
}
