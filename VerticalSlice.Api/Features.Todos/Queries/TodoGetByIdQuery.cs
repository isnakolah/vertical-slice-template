using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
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
        [FromRoute] TodoId Id
    ) : IHttpRequest<TodoGetDto>;

public sealed class TodoGetByIdQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IMapper mapper
    ) : IHttpRequestHandler<TodoGetByIdQuery, TodoGetDto>
{
    public async Task<ApiResponse<TodoGetDto>> Handle(TodoGetByIdQuery request, CancellationToken cancellationToken)
    {
        var todo = await dbContext
            .GetQueryable<Todo>()
            .Where(todo => dbContext
                .GetQueryable<OrganizationUser>()
                .Any(member =>
                    member.OrganizationId == todo.OrganizationId
                    && member.UserId == currentUser.UserId
                    && member.Status == OrganizationUserStatus.Active
                    && !member.IsDeleted))
            .Where(todo => todo.Id == request.Id)
            .ProjectTo<TodoGetDto>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);

        // The same response as a todo that doesn't exist, so outsiders can't tell which IDs are real.
        if (todo is null)
            return ApiResult.NotFound<TodoGetDto>("Todo not found");

        return ApiResult.Ok(todo);
    }
}
