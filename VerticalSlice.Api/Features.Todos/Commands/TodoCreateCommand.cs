using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.Queries;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Todos.Commands;

[Authorize]
[CreateCommand(
    route: Routes.Todos.Create,
    summary: "Create a todo",
    description: "Creates a todo in the current user's organization and returns it."
)]
public sealed record TodoCreateCommand(
        [FromBody] TodoWriteDTO Todo
    ) : ICreateHttpRequest<TodoGetDTO>;

public sealed class TodoCreateCommandValidator : AbstractValidator<TodoCreateCommand>
{
    public TodoCreateCommandValidator()
    {
        RuleFor(command => command.Todo)
            .NotNull()
            .SetValidator(new TodoWriteDTOValidator());
    }
}

public sealed class TodoCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IMapper mapper
    ) : ICreateHttpRequestHandler<TodoCreateCommand, TodoGetDTO>
{
    public async Task<CreatedAtRoute<ApiResponse<TodoGetDTO>>> Handle(TodoCreateCommand request, CancellationToken cancellationToken)
    {
        var todo = Entities.Todo.Create(
            organizationId: currentUser.OrganizationID,
            title: request.Todo.Title,
            notes: request.Todo.Notes);

        dbContext.Add(todo);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.CreatedAt<TodoGetByIdQuery, TodoGetDTO>(
            id: todo.ID,
            data: mapper.Map<TodoGetDTO>(todo));
    }
}
