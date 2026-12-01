using System.Linq.Expressions;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using IConfigurationProvider = AutoMapper.IConfigurationProvider;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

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
        IApplicationDbContext dbContext,
        IConfigurationProvider mapperCfg
    ) : ISortedPaginatedHttpRequestHandler<UserGetListQuery, UserViewModel>
{
    public async Task<PaginatedApiResponse<UserViewModel>> HandleAsync(UserGetListQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext.GetQueryable<ApplicationUser>()
            .ConditionalWhere(
                condition: request.IsActive.HasValue,
                predicate: user => user.IsActive)
            .ConditionalWhere(
                condition: !string.IsNullOrWhiteSpace(request.SearchTerm),
                predicate: user =>
                    user.FirstName.StartsWith(request.SearchTerm!)
                    || user.LastName.StartsWith(request.SearchTerm!)
                    || user.Email.StartsWith(request.SearchTerm!));

        var page = await (request.SortBy switch
        {
            UserSortBy.FirstName => Page(user => user.FirstName),
            UserSortBy.LastName => Page(user => user.LastName),
            UserSortBy.Email => Page(user => user.Email),
            _ => Page(user => user.CreatedOn),
        });

        var users = await page
            .ProjectTo<UserViewModel>(mapperCfg)
            .ToArrayAsync(cancellationToken);

        var pageSize = IQueryableExtensions.ClampPageSize(request.PageSize);
        var nextId = users.Length == pageSize ? users[^1].Id : string.Empty;

        return ApiResult.Ok(users, request.LastId.GetValueOrDefault(), nextId, pageSize);

        Task<IQueryable<ApplicationUser>> Page<TKey>(Expression<Func<ApplicationUser, TKey>> sortKey) =>
            query.PageAsync(sortKey, request.SortDescending, user => user.Id, request.LastId, request.PageSize, cancellationToken);
    }
}
