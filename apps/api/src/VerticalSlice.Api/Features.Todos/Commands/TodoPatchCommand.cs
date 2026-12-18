using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoPatchOutcome = Outcome<
    TodoViewModel,
    TodoErrors.NotFound,
    RequestErrors.PreconditionFailed,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Update part of a todo</summary>
/// <remarks>
/// Applies a JSON Merge Patch (application/merge-patch+json) to a todo: only the members sent change, and
/// "<see cref="TodoPatchDTO.Notes"/>": null clears the notes. Send its ETag in <paramref name="IfMatch"/> to update only the
/// version you read.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.Todos.Patch, FeatureKind.Operational)]
[PatchCommand(Routes.Todos.Item)]
public sealed record TodoPatchCommand(
        [FromRoute] TodoId Id,
        [FromBody] TodoPatchDTO Todo,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : IValidatable, IHasRequestPromises<TodoPatchCommand>
{
    public static void Promises(RequestPromises<TodoPatchCommand> it) => it
        .IsAbout<Todo>().SeenBy(Audience.ItsMembers).OthersGet<TodoErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers)
        .Decides((todo, request, caller) => todo.Update(request.Todo.Title.Or(todo.Title), request.Todo.Notes.Or(todo.Notes)));

    // The body's rules come from TodoPatchDTO.
    public void Validate(Rules rules)
    {
        rules.For(Id).NotEmpty();
    }
}

public sealed class TodoPatchCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<TodoPatchCommand, TodoPatchOutcome>
{
    public async Task<TodoPatchOutcome> HandleAsync(TodoPatchCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext
            .GetQueryable<Todo>()
            .FirstOrErrorAsync(existing => existing.Id == request.Id, () => new TodoErrors.NotFound(request.Id), cancellationToken);

        if (error is TodoErrors.NotFound)
            return error;

        RequestErrors.PreconditionFailed? stale = ETag.Check(request.IfMatch, todo.Version);

        if (stale is RequestErrors.PreconditionFailed)
            return stale;

        todo.Update(
            title: request.Todo.Title.Or(todo.Title),
            notes: request.Todo.Notes.Or(todo.Notes));

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<TodoPatchOutcome>();

        return todo.ToTodoViewModel();
    }
}
