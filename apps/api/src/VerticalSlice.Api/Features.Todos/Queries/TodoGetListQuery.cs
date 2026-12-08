using System.ComponentModel;
using System.Linq.Expressions;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Todos.Queries;

using TodoGetListOutcome = Outcome<
    Page<TodoViewModel>,
    PagingErrors.InvalidCursor,
    RequestErrors.Invalid>;

[Authorize]
[FeatureFlag("Features.Todos.TodoGetList", FeatureKind.Operational)]
[Query(
    route: Routes.Todos.Collection,
    summary: "List todos",
    description: "Returns a page of todos in the current user's organization as { data, nextCursor }. Pass nextCursor back as cursor for the next page; it's left out on the last page. Filter by completed and by q, which matches the start of the title. sort is createdAt or title, with a leading '-' for descending (default -createdAt). limit is at least 1 (default 20); more than 100 is lowered to 100."
)]
public sealed record TodoGetListQuery(
        [FromQuery, Description("true for completed todos only, false for open ones only. Leave it out for both.")] bool? Completed = null,
        [FromQuery] string? Q = null,
        [FromQuery] string? Cursor = null,
        [FromQuery] int? Limit = null,
        [FromQuery] string? Sort = null
    ) : IPagedRequest, IValidatable
{
    public static readonly string[] SortFields = ["createdAt", "title"];
    public const string DefaultSort = "-createdAt";

    public void Validate(Rules rules)
    {
        Paging.Validate(rules, Limit, Sort, SortFields);
    }
}

public sealed class TodoGetListQueryHandler(
        IApplicationDbContext dbContext,
        ICursorCodec cursors
    ) : IRequestHandler<TodoGetListQuery, TodoGetListOutcome>
{
    public async Task<TodoGetListOutcome> HandleAsync(TodoGetListQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Todo> query = dbContext
            .GetQueryable<Todo>()
            .ConditionalWhere(
                condition: request.Completed.HasValue,
                predicate: todo => todo.IsCompleted == request.Completed)
            .ConditionalWhere(
                condition: !string.IsNullOrWhiteSpace(request.Q),
                predicate: todo => todo.Title.StartsWith(request.Q!));

        SortOrder sort = SortOrder.Parse(request.Sort, TodoGetListQuery.DefaultSort);
        string filter = DataProtectionCursorCodec.HashFilters(request.Completed, request.Q);

        (PageQuery<Todo> page, PagingErrors.InvalidCursor? error) = await (sort.Field switch
        {
            "title" => Page(todo => todo.Title),
            _ => Page(todo => todo.CreatedOn),
        });

        if (error is PagingErrors.InvalidCursor)
            return error;

        TodoViewModel[] todos = await page.Rows
            .ProjectToTodoViewModel()
            .ToArrayAsync(cancellationToken);

        return page.ToPage(todos, todo => todo.Id);

        Task<Outcome<PageQuery<Todo>, PagingErrors.InvalidCursor>> Page<TKey>(Expression<Func<Todo, TKey>> sortKey) =>
            query.PageAsync(request, sort, filter, cursors, sortKey, todo => todo.Id, cancellationToken);
    }
}
