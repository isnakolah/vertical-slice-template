using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;

using VerticalSlice.Api.Features.Todos.ViewModels;
namespace VerticalSlice.Api.Features.Todos.Queries;

using TodoGetByIdOutcome = Outcome<
    TodoViewModel,
    TodoErrors.NotFound>;

[Authorize]
[FeatureFlag("Features.Todos.TodoGetById", FeatureKind.Operational)]
[Query(
    route: Routes.Todos.Item,
    summary: "Get a todo by ID",
    description: "Returns a todo from one of the current user's organizations, with its version in ETag. Send that ETag in If-None-Match to get 304 when it hasn't changed."
)]
public sealed record TodoGetByIdQuery(
        [FromRoute] TodoId Id
    );

public sealed class TodoGetByIdQueryHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<TodoGetByIdQuery, TodoGetByIdOutcome>
{
    public async Task<TodoGetByIdOutcome> HandleAsync(TodoGetByIdQuery request, CancellationToken cancellationToken)
    {
        return await dbContext
            .GetQueryable<Todo>()
            .Where(todo => todo.Id == request.Id)
            .ProjectToTodoViewModel()
            .FirstOrErrorAsync(_ => true, () => new TodoErrors.NotFound(request.Id), cancellationToken);
    }
}
