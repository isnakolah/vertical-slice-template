using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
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
        [FromRoute] TodoId Id
    ) : IHttpRequest<TodoGetDto>;

public sealed class TodoCompleteCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IDateTimeService dateTime,
        IMapper mapper
    ) : IHttpRequestHandler<TodoCompleteCommand, TodoGetDto>
{
    public async Task<ApiResponse<TodoGetDto>> Handle(TodoCompleteCommand request, CancellationToken cancellationToken)
    {
        var todo = await dbContext
            .GetQueryable<Todo>()
            .FirstOrDefaultAsync(todo => todo.Id == request.Id, cancellationToken);

        if (todo is null)
            return ApiResult.NotFound<TodoGetDto>("Todo not found");

        todo.Complete(dateTime.UtcNow);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.Ok(mapper.Map<TodoGetDto>(todo));
    }
}
