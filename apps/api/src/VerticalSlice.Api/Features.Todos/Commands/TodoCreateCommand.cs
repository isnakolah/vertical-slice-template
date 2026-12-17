using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoCreateOutcome = Outcome<
    TodoViewModel,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Create a todo</summary>
/// <remarks>
/// Creates a todo in the current user's organization and returns it, with its URL in Location. Send an Idempotency-Key to
/// retry safely.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.Todos.Create, FeatureKind.Operational)]
[CreateCommand(Routes.Todos.Collection, location: Routes.Todos.Item)]
public sealed record TodoCreateCommand([FromBody] TodoCreateDTO Todo) : IHasRequestPromises<TodoCreateCommand>
{
    // In the organization the caller's access token is for.
    public static void Promises(RequestPromises<TodoCreateCommand> promises) => promises
        .Allows(Audience.SignedIn)
        .Creates((request, caller) => Entities.Todo.Create(caller.OrganizationId, request.Todo.Title, request.Todo.Notes));
}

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

        if (saveError is { } failed)
            return failed.PassOn<TodoCreateOutcome>();

        return todo.ToTodoViewModel();
    }
}
