using System.ComponentModel;
using System.Linq.Expressions;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Queries;

using UserGetListOutcome = Outcome<
    Page<UserViewModel>,
    PagingErrors.InvalidCursor,
    RequestErrors.Invalid>;

[Authorize]
[Query(
    route: Routes.Users.Collection,
    summary: "List users",
    description: "Returns a page of the users you can see (yourself, and the people in your organizations; everyone, for a system admin) as { data, nextCursor }. Pass nextCursor back as cursor for the next page; it's left out on the last page. Filter by active and by q, which matches the start of a first name, last name or email. sort is createdAt, firstName, lastName or email, with a leading '-' for descending (default -createdAt). limit is at least 1 (default 20); more than 100 is lowered to 100."
)]
public sealed record UserGetListQuery(
        [FromQuery, Description("true for active users only, false for inactive ones only. Leave it out for both.")] bool? Active = null,
        [FromQuery] string? Q = null,
        [FromQuery] string? Cursor = null,
        [FromQuery] int? Limit = null,
        [FromQuery] string? Sort = null
    ) : IPagedRequest, IValidatable
{
    public static readonly string[] SortFields = ["createdAt", "firstName", "lastName", "email"];
    public const string DefaultSort = "-createdAt";

    public void Validate(Rules rules)
    {
        Paging.Validate(rules, Limit, Sort, SortFields);
    }
}

public sealed class UserGetListQueryHandler(
        ICurrentUserAccess access,
        ICursorCodec cursors
    ) : IRequestHandler<UserGetListQuery, UserGetListOutcome>
{
    public async Task<UserGetListOutcome> HandleAsync(UserGetListQuery request, CancellationToken cancellationToken)
    {
        IQueryable<ApplicationUser> visibleUsers = await access.VisibleUsersAsync(cancellationToken);

        IQueryable<ApplicationUser> query = visibleUsers
            .ConditionalWhere(
                condition: request.Active.HasValue,
                predicate: user => user.IsActive == request.Active)
            .ConditionalWhere(
                condition: !string.IsNullOrWhiteSpace(request.Q),
                predicate: user =>
                    user.FirstName.StartsWith(request.Q!)
                    || user.LastName.StartsWith(request.Q!)
                    || user.Email.StartsWith(request.Q!));

        SortOrder sort = SortOrder.Parse(request.Sort, UserGetListQuery.DefaultSort);
        string filter = DataProtectionCursorCodec.HashFilters(request.Active, request.Q);

        (PageQuery<ApplicationUser> page, PagingErrors.InvalidCursor? error) = await (sort.Field switch
        {
            "firstName" => Page(user => user.FirstName),
            "lastName" => Page(user => user.LastName),
            "email" => Page(user => user.Email),
            _ => Page(user => user.CreatedOn),
        });

        if (error is PagingErrors.InvalidCursor)
            return error;

        UserViewModel[] users = await page.Rows
            .ProjectToUserViewModel()
            .ToArrayAsync(cancellationToken);

        return page.ToPage(users, user => user.Id);

        Task<Outcome<PageQuery<ApplicationUser>, PagingErrors.InvalidCursor>> Page<TKey>(Expression<Func<ApplicationUser, TKey>> sortKey) =>
            query.PageAsync(request, sort, filter, cursors, sortKey, user => user.Id, cancellationToken);
    }
}
