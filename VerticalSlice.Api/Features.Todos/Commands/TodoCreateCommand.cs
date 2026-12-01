using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.Queries;
using Microsoft.AspNetCore.Mvc;

using VerticalSlice.Api.Features.Todos.ViewModels;
namespace VerticalSlice.Api.Features.Todos.Commands;

[Authorize]
[CreateCommand(
    route: Routes.Todos.Create,
    summary: "Create a todo",
    description: "Creates a todo in the current user's organization and returns it."
)]
public sealed record TodoCreateCommand([FromBody] TodoCreateDTO Todo)
    : ICreateHttpRequest<TodoViewModel>;

public sealed class TodoCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IMapper mapper
    ) : ICreateHttpRequestHandler<TodoCreateCommand, TodoViewModel>
{
    public async Task<CreatedAtRoute<ApiResponse<TodoViewModel>>> HandleAsync(TodoCreateCommand request, CancellationToken cancellationToken)
    {
        var todo = Todo.Create(
            organizationId: currentUser.OrganizationId,
            title: request.Todo.Title,
            notes: request.Todo.Notes);

        dbContext.Add(todo);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.CreatedAt<TodoGetByIdQuery, TodoViewModel>(
            id: todo.Id,
            data: mapper.Map<TodoViewModel>(todo));
    }
}
