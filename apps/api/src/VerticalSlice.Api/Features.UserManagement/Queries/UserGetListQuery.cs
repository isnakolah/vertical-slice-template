using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Queries;

using UserGetListOutcome = Outcome<
    Page<UserViewModel>,
    PagingErrors.InvalidCursor,
    RequestErrors.Invalid>;

/// <summary>List users</summary>
/// <remarks>
/// Returns a page of the users you can see (yourself, and the people in your organizations; everyone, for a system admin) as
/// { <see cref="Page{T}.Data"/>, <see cref="Page{T}.NextCursor"/> }. Pass <see cref="Page{T}.NextCursor"/> back as
/// <paramref name="Cursor"/> for the next page; it's left out on the last page. Filter by <paramref name="Active"/> and by
/// <paramref name="Q"/>, which matches the start of a first name, last name or email. <paramref name="Sort"/> is
/// <see cref="UserViewModel.CreatedAt"/>, <see cref="UserViewModel.FirstName"/>, <see cref="UserViewModel.LastName"/> or
/// <see cref="UserViewModel.Email"/>, with a leading '-' for descending (default
/// -<see cref="UserViewModel.CreatedAt"/>). <paramref name="Limit"/> is at least 1 (default
/// <see cref="Paging.DefaultLimit"/>); more than <see cref="Paging.MaxLimit"/> is lowered to <see cref="Paging.MaxLimit"/>.
/// </remarks>
/// <param name="Active">
/// <see langword="true"/> for active users only, <see langword="false"/> for inactive ones only. Leave it out for both.
/// </param>
[Authorize]
[Query(Routes.Users.Collection)]
public sealed record UserGetListQuery(
        [FromQuery] bool? Active = null,
        [FromQuery] string? Q = null,
        [FromQuery] string? Cursor = null,
        [FromQuery] int? Limit = null,
        [FromQuery] string? Sort = null
    ) : IPagedRequest<UserGetListQuery, ApplicationUser>, IHasRequestPromises<UserGetListQuery>
{
    public static void Promises(RequestPromises<UserGetListQuery> promises) => promises
        .Allows(Audience.SignedIn)
        .Lists<ApplicationUser>(seenBy: Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins);

    public static SortKeys<ApplicationUser> Sorts { get; } = SortKeys.From(UserViewModel.Projection)
        .AddDefaultDescending(user => user.CreatedAt)
        .Add(user => user.FirstName)
        .Add(user => user.LastName)
        .Add(user => user.Email);

    public void Validate(Rules rules) => Paging.Validate(rules, this);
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

        (PageQuery<ApplicationUser> page, PagingErrors.InvalidCursor? error) = await query
            .PageAsync(
                request: request,
                cursors: cursors,
                idSelector: user => user.Id,
                cancellationToken: cancellationToken);

        if (error is PagingErrors.InvalidCursor)
            return error;

        UserViewModel[] users = await page.Rows
            .ProjectToUserViewModel()
            .ToArrayAsync(cancellationToken);

        return page.ToPage(users, user => user.Id);
    }
}
