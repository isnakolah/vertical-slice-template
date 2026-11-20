using System.Linq.Expressions;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using IConfigurationProvider = AutoMapper.IConfigurationProvider;

namespace VerticalSlice.Api.Features.Todos.Queries;

public enum TodoSortBy { CreatedOn, Title }

[Authorize]
[Query(
    route: Routes.Todos.List,
    summary: "List todos",
    description: "Returns a sortable, cursor-paginated list of todos in the current user's organizations. Optionally filters by completion status and a search term matching the start of the title."
)]
public sealed record TodoGetListQuery(
        [FromQuery] bool? IsCompleted = null,
        [FromQuery] TodoId? LastId = null,
        [FromQuery] int? PageSize = 10,
        [FromQuery] string? SearchTerm = null,
        [FromQuery] TodoSortBy SortBy = TodoSortBy.CreatedOn,
        [FromQuery] bool SortDescending = true
    ) : ISortedPaginatedHttpRequest<TodoId, TodoSortBy, TodoGetDto>;

public sealed class TodoGetListQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IConfigurationProvider mapperCfg
    ) : ISortedPaginatedHttpRequestHandler<TodoGetListQuery, TodoGetDto>
{
    public async Task<PaginatedApiResponse<TodoGetDto>> Handle(TodoGetListQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext
            .GetQueryable<Todo>()
            .Where(todo => dbContext
                .GetQueryable<OrganizationUser>()
                .Any(member =>
                    member.OrganizationId == todo.OrganizationId
                    && member.UserId == currentUser.UserId
                    && member.Status == OrganizationUserStatus.Active
                    && !member.IsDeleted))
            .ConditionalWhere(
                condition: request.IsCompleted.HasValue,
                predicate: todo => todo.IsCompleted == request.IsCompleted)
            .ConditionalWhere(
                condition: !string.IsNullOrWhiteSpace(request.SearchTerm),
                predicate: todo => todo.Title.StartsWith(request.SearchTerm!));

        var page = await (request.SortBy switch
        {
            TodoSortBy.Title => Page(todo => todo.Title),
            _ => Page(todo => todo.CreatedOn),
        });

        var todos = await page
            .ProjectTo<TodoGetDto>(mapperCfg)
            .ToArrayAsync(cancellationToken);

        var pageSize = IQueryableExtensions.ClampPageSize(request.PageSize);
        var nextId = todos.Length == pageSize ? todos[^1].Id : string.Empty;

        return ApiResult.Ok(todos, request.LastId.GetValueOrDefault(), nextId, pageSize);

        Task<IQueryable<Todo>> Page<TKey>(Expression<Func<Todo, TKey>> sortKey) =>
            query.PageAsync(sortKey, request.SortDescending, todo => todo.Id, request.LastId, request.PageSize, cancellationToken);
    }
}
