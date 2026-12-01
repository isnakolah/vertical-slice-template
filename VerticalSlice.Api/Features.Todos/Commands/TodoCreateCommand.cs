using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.Queries;
using Microsoft.AspNetCore.Mvc;

using VerticalSlice.Api.Features.Todos.ViewModels;
namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoCreateOutcome = Outcome<
    CreatedAtRoute<ApiResponse<TodoViewModel>>,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[CreateCommand(
    route: Routes.Todos.Create,
    summary: "Create a todo",
    description: "Creates a todo in the current user's organization and returns it."
)]
public sealed record TodoCreateCommand([FromBody] TodoCreateDTO Todo);

public sealed class TodoCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser
    ) : IRequestHandler<TodoCreateCommand, TodoCreateOutcome>
{
    public async Task<TodoCreateOutcome> HandleAsync(TodoCreateCommand request, CancellationToken cancellationToken)
    {
        Todo todo = Todo.Create(
            organizationId: currentUser.OrganizationId,
            title: request.Todo.Title,
            notes: request.Todo.Notes);

        dbContext.Add(todo);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return ApiResult.CreatedAt<TodoGetByIdQuery, TodoViewModel>(
            id: todo.Id,
            data: todo.ToTodoViewModel());
    }
}
