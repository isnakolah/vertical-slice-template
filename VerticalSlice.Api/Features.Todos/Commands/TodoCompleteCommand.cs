using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Todos.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Todos.Complete,
    summary: "Complete a todo",
    description: "Marks a todo in one of the current user's organizations as completed."
)]
public sealed record TodoCompleteCommand(
        [FromRoute] TodoID ID
    ) : IHttpRequest<TodoGetDTO>;

public sealed class TodoCompleteCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IDateTimeService dateTime,
        IMapper mapper
    ) : IHttpRequestHandler<TodoCompleteCommand, TodoGetDTO>
{
    public async Task<ApiResponse<TodoGetDTO>> Handle(TodoCompleteCommand request, CancellationToken cancellationToken)
    {
        var todo = await dbContext
            .VisibleTodos(currentUser)
            .FirstOrDefaultAsync(todo => todo.ID == request.ID, cancellationToken);

        if (todo is null)
            return ApiResult.NotFound<TodoGetDTO>("Todo not found");

        todo.Complete(dateTime.UtcNow);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.Ok(mapper.Map<TodoGetDTO>(todo));
    }
}
