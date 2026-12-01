using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;

using VerticalSlice.Api.Features.Todos.ViewModels;
namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoUpdateOutcome = Outcome<
    TodoViewModel,
    TodoErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[UpdateCommand(
    route: Routes.Todos.Update,
    summary: "Update a todo",
    description: "Replaces the title and notes of a todo in one of the current user's organizations."
)]
public sealed record TodoUpdateCommand(
        [FromRoute] TodoId Id,
        [FromBody] TodoCreateDTO Todo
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

        if (error is TodoErrors.NotFound) return error;

        todo.Update(request.Todo.Title, request.Todo.Notes);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Todos have no concurrency token, so a change since the read means the todo was deleted.
                PersistenceErrors.Changed => new TodoErrors.NotFound(request.Id),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return todo.ToTodoViewModel();
    }
}
