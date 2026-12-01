using System.Linq.Expressions;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.Todos.ViewModels;
namespace VerticalSlice.Api.Features.Todos.Queries;

using TodoGetListOutcome = Outcome<
    PaginatedApiResponse<TodoViewModel>,
    PagingErrors.CursorNotFound>;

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
    ) : ISortedPaginatedHttpRequest<TodoId, TodoSortBy, TodoViewModel>;

public sealed class TodoGetListQueryHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<TodoGetListQuery, TodoGetListOutcome>
{
    public async Task<TodoGetListOutcome> HandleAsync(TodoGetListQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Todo> query = dbContext
            .GetQueryable<Todo>()
            .ConditionalWhere(
                condition: request.IsCompleted.HasValue,
                predicate: todo => todo.IsCompleted == request.IsCompleted)
            .ConditionalWhere(
                condition: !string.IsNullOrWhiteSpace(request.SearchTerm),
                predicate: todo => todo.Title.StartsWith(request.SearchTerm!));

        (IQueryable<Todo> page, PagingErrors.CursorNotFound? error) = await (request.SortBy switch
        {
            TodoSortBy.Title => Page(todo => todo.Title),
            _ => Page(todo => todo.CreatedOn),
        });

        if (error is PagingErrors.CursorNotFound)
            return error;

        TodoViewModel[] todos = await page
            .ProjectToTodoViewModel()
            .ToArrayAsync(cancellationToken);

        int pageSize = IQueryableExtensions.ClampPageSize(request.PageSize);
        string nextId = todos.Length == pageSize ? todos[^1].Id : string.Empty;

        return ApiResult.Ok(todos, request.LastId.GetValueOrDefault(), nextId, pageSize);

        Task<Outcome<IQueryable<Todo>, PagingErrors.CursorNotFound>> Page<TKey>(Expression<Func<Todo, TKey>> sortKey) =>
            query.PageAsync(sortKey, request.SortDescending, todo => todo.Id, request.LastId, request.PageSize, cancellationToken);
    }
}
