using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Todos.Queries;

[Authorize]
[Query(
    route: Routes.Todos.GetById,
    summary: "Get a todo by ID",
    description: "Returns a todo from one of the current user's organizations."
)]
public sealed record TodoGetByIdQuery(
        [FromRoute] TodoID ID
    ) : IHttpRequest<TodoGetDTO>;

public sealed class TodoGetByIdQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IMapper mapper
    ) : IHttpRequestHandler<TodoGetByIdQuery, TodoGetDTO>
{
    public async Task<ApiResponse<TodoGetDTO>> Handle(TodoGetByIdQuery request, CancellationToken cancellationToken)
    {
        var todo = await dbContext
            .VisibleTodos(currentUser)
            .Where(todo => todo.ID == request.ID)
            .ProjectTo<TodoGetDTO>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);

        // The same response as a todo that doesn't exist, so outsiders can't tell which IDs are real.
        if (todo is null)
            return ApiResult.NotFound<TodoGetDTO>("Todo not found");

        return ApiResult.Ok(todo);
    }
}
