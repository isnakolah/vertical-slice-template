using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Todos.Queries;

using TodoGetListOutcome = Outcome<
    Page<TodoViewModel>,
    PagingErrors.InvalidCursor,
    RequestErrors.Invalid>;

/// <summary>List todos</summary>
/// <remarks>
/// Returns a page of todos in the current user's organization as
/// { <see cref="Page{T}.Data"/>, <see cref="Page{T}.NextCursor"/> }. Pass <see cref="Page{T}.NextCursor"/> back as
/// <paramref name="Cursor"/> for the next page; it's left out on the last page. Filter by <paramref name="Completed"/> and by
/// <paramref name="Q"/>, which matches the start of the title. <paramref name="Sort"/> is
/// <see cref="TodoViewModel.CreatedAt"/> or <see cref="TodoViewModel.Title"/>, with a leading '-' for descending (default
/// -<see cref="TodoViewModel.CreatedAt"/>). <paramref name="Limit"/> is at least 1 (default
/// <see cref="Paging.DefaultLimit"/>); more than <see cref="Paging.MaxLimit"/> is lowered to <see cref="Paging.MaxLimit"/>.
/// </remarks>
/// <param name="Completed">
/// <see langword="true"/> for completed todos only, <see langword="false"/> for open ones only. Leave it out for both.
/// </param>
[Authorize]
[FeatureFlag(FeatureKeys.Todos.GetList, FeatureKind.Operational)]
[Query(Routes.Todos.Collection)]
public sealed record TodoGetListQuery(
        [FromQuery] bool? Completed = null,
        [FromQuery] string? Q = null,
        [FromQuery] string? Cursor = null,
        [FromQuery] int? Limit = null,
        [FromQuery] string? Sort = null
    ) : IPagedRequest<TodoGetListQuery, Todo>, IHasRequestPromises<TodoGetListQuery>
{
    public static void Promises(RequestPromises<TodoGetListQuery> promises) => promises
        .Allows(Audience.SignedIn)
        .Lists<Todo>(seenBy: Audience.ItsMembers);

    public static SortKeys<Todo> Sorts { get; } = SortKeys.From(TodoViewModel.Projection)
        .AddDefaultDescending(todo => todo.CreatedAt)
        .Add(todo => todo.Title);

    public void Validate(Rules rules) => Paging.Validate(rules, this);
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

        (PageQuery<Todo> page, PagingErrors.InvalidCursor? error) = await query
            .PageAsync(
                request: request,
                cursors: cursors,
                idSelector: todo => todo.Id,
                cancellationToken: cancellationToken);

        if (error is PagingErrors.InvalidCursor)
            return error;

        TodoViewModel[] todos = await page.Rows
            .ProjectToTodoViewModel()
            .ToArrayAsync(cancellationToken);

        return page.ToPage(todos, todo => todo.Id);
    }
}
