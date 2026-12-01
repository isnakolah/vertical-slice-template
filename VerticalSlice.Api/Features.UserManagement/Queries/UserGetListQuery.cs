using System.Linq.Expressions;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

using UserGetListOutcome = Outcome<
    PaginatedApiResponse<UserViewModel>,
    PagingErrors.CursorNotFound>;

public enum UserSortBy {FirstName, LastName, Email, CreatedAt}

[Authorize]
[Query(
    route: Routes.Users.List,
    summary: "Retrieve a paginated list of users",
    description: "Returns a sortable, paginated collection of users. Supports optional filters: active status, a search term matching the start of a first name, last name or email, and cursor-based pagination via LastId and PageSize."
)]
public sealed record UserGetListQuery(
        [FromQuery] bool? IsActive,
        [FromQuery] ApplicationUserId? LastId = null,
        [FromQuery] int? PageSize = 10,
        [FromQuery] string? SearchTerm = null,
        [FromQuery] UserSortBy SortBy = UserSortBy.CreatedAt,
        [FromQuery] bool SortDescending = true
    ) : ISortedPaginatedHttpRequest<ApplicationUserId, UserSortBy, UserViewModel>
{
    public int? PageSize { get; } = Math.Clamp(PageSize ?? 0, 1, 100);
}

public sealed class UserGetListQueryHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<UserGetListQuery, UserGetListOutcome>
{
    public async Task<UserGetListOutcome> HandleAsync(UserGetListQuery request, CancellationToken cancellationToken)
    {
        IQueryable<ApplicationUser> query = dbContext.GetQueryable<ApplicationUser>()
            .ConditionalWhere(
                condition: request.IsActive.HasValue,
                predicate: user => user.IsActive == request.IsActive)
            .ConditionalWhere(
                condition: !string.IsNullOrWhiteSpace(request.SearchTerm),
                predicate: user =>
                    user.FirstName.StartsWith(request.SearchTerm!)
                    || user.LastName.StartsWith(request.SearchTerm!)
                    || user.Email.StartsWith(request.SearchTerm!));

        (IQueryable<ApplicationUser> page, PagingErrors.CursorNotFound? error) = await (request.SortBy switch
        {
            UserSortBy.FirstName => Page(user => user.FirstName),
            UserSortBy.LastName => Page(user => user.LastName),
            UserSortBy.Email => Page(user => user.Email),
            _ => Page(user => user.CreatedOn),
        });

        if (error is PagingErrors.CursorNotFound)
            return error;

        UserViewModel[] users = await page
            .ProjectToUserViewModel()
            .ToArrayAsync(cancellationToken);

        int pageSize = IQueryableExtensions.ClampPageSize(request.PageSize);
        string nextId = users.Length == pageSize ? users[^1].Id : string.Empty;

        return ApiResult.Ok(users, request.LastId.GetValueOrDefault(), nextId, pageSize);

        Task<Outcome<IQueryable<ApplicationUser>, PagingErrors.CursorNotFound>> Page<TKey>(Expression<Func<ApplicationUser, TKey>> sortKey) =>
            query.PageAsync(sortKey, request.SortDescending, user => user.Id, request.LastId, request.PageSize, cancellationToken);
    }
}
