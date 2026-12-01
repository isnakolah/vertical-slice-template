using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.Todos.ViewModels;
namespace VerticalSlice.Api.Features.Todos.Queries;

[Authorize]
[Query(
    route: Routes.Todos.GetById,
    summary: "Get a todo by ID",
    description: "Returns a todo from one of the current user's organizations."
)]
public sealed record TodoGetByIdQuery(
        [FromRoute] TodoId Id
    ) : IHttpRequest<TodoViewModel>;

public sealed class TodoGetByIdQueryHandler(
        IApplicationDbContext dbContext,
        IMapper mapper
    ) : IHttpRequestHandler<TodoGetByIdQuery, TodoViewModel>
{
    public async Task<ApiResponse<TodoViewModel>> HandleAsync(TodoGetByIdQuery request, CancellationToken cancellationToken)
    {
        var todo = await dbContext
            .GetQueryable<Todo>()
            .Where(todo => todo.Id == request.Id)
            .ProjectTo<TodoViewModel>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);

        return todo is null
            ? ApiResult.NotFound<TodoViewModel>("Todo not found")
            : ApiResult.Ok(todo);
    }
}
