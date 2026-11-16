using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Todos.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Todos.Update,
    summary: "Update a todo",
    description: "Replaces the title and notes of a todo in one of the current user's organizations."
)]
public sealed record TodoUpdateCommand(
        [FromRoute] TodoID ID,
        [FromBody] TodoWriteDTO Todo
    ) : IHttpRequest<TodoGetDTO>;

public sealed class TodoUpdateCommandValidator : AbstractValidator<TodoUpdateCommand>
{
    public TodoUpdateCommandValidator()
    {
        RuleFor(command => command.ID).NotEmpty();

        RuleFor(command => command.Todo)
            .NotNull()
            .SetValidator(new TodoWriteDTOValidator());
    }
}

public sealed class TodoUpdateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IMapper mapper
    ) : IHttpRequestHandler<TodoUpdateCommand, TodoGetDTO>
{
    public async Task<ApiResponse<TodoGetDTO>> Handle(TodoUpdateCommand request, CancellationToken cancellationToken)
    {
        var todo = await dbContext
            .VisibleTodos(currentUser)
            .FirstOrDefaultAsync(todo => todo.ID == request.ID, cancellationToken);

        if (todo is null)
            return ApiResult.NotFound<TodoGetDTO>("Todo not found");

        todo.Update(request.Todo.Title, request.Todo.Notes);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.Ok(mapper.Map<TodoGetDTO>(todo));
    }
}
