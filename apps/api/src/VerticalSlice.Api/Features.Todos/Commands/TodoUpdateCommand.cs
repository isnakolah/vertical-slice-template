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

[Authorize]
[FeatureFlag("Features.Todos.TodoUpdate", FeatureKind.Operational)]
[UpdateCommand(
    route: Routes.Todos.Item,
    summary: "Replace a todo",
    description: "Replaces the title and notes of a todo in one of the current user's organizations. Send its ETag in If-Match to update only the version you read."
)]
public sealed record TodoUpdateCommand(
        [FromRoute] TodoId Id,
        [FromBody] TodoCreateDTO Todo,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : IValidatable
{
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

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Changed or deleted by another request since the read: the version is the concurrency token.
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return todo.ToTodoViewModel();
    }
}
