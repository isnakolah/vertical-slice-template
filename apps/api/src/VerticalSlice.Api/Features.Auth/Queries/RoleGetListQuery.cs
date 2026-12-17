using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Auth.ViewModels;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Auth.Queries;

using RoleGetListOutcome = Outcome<
    Page<RoleViewModel>,
    PagingErrors.InvalidCursor,
    RequestErrors.Invalid>;

/// <summary>List roles</summary>
/// <remarks>
/// Returns a page of the roles you can see (those of the organizations you're an active member of; every role, for a system
/// admin) as { <see cref="Page{T}.Data"/>, <see cref="Page{T}.NextCursor"/> }. Pass <see cref="Page{T}.NextCursor"/> back as
/// <paramref name="Cursor"/> for the next page; it's left out on the last page. Filter by <paramref name="Active"/> and by
/// <paramref name="Q"/>, which matches the start of a role's name, ignoring case. <paramref name="Sort"/> is
/// <see cref="RoleViewModel.Name"/> or <see cref="RoleViewModel.CreatedAt"/>, with a leading '-' for descending (default
/// <see cref="RoleViewModel.Name"/>). <paramref name="Limit"/> is at least 1 (default <see cref="Paging.DefaultLimit"/>); more
/// than <see cref="Paging.MaxLimit"/> is lowered to <see cref="Paging.MaxLimit"/>.
/// </remarks>
/// <param name="Active">
/// <see langword="true"/> for active roles only, <see langword="false"/> for inactive ones only. Leave it out for both.
/// </param>
[Authorize]
[Query(Routes.Roles.Collection)]
public sealed record RoleGetListQuery(
        [FromQuery] bool? Active = null,
        [FromQuery] string? Q = null,
        [FromQuery] string? Cursor = null,
        [FromQuery] int? Limit = null,
        [FromQuery] string? Sort = null
    ) : IPagedRequest<RoleGetListQuery, Role>, IHasRequestPromises<RoleGetListQuery>
{
    public static void Promises(RequestPromises<RoleGetListQuery> promises) => promises
        .Allows(Audience.SignedIn)
        .Lists<Role>(seenBy: Audience.ItsMembers | Audience.SystemAdmins);

    public static SortKeys<Role> Sorts { get; } = SortKeys.From(RoleViewModel.Projection)
        .AddDefault(role => role.Name)
        .Add(role => role.CreatedAt);

    public void Validate(Rules rules) => Paging.Validate(rules, this);
}

public sealed class RoleGetListQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access,
        ICursorCodec cursors
    ) : IRequestHandler<RoleGetListQuery, RoleGetListOutcome>
{
    public async Task<RoleGetListOutcome> HandleAsync(RoleGetListQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Organization> organizations = await access.VisibleOrganizationsAsync(cancellationToken);

        IQueryable<Role> query = dbContext
            .GetQueryable<Role>()
            // Only the roles of organizations the caller can see, as RoleGetByIdQuery reads them.
            .Where(role => organizations.Any(organization => organization.Id == role.OrganizationId))
            .ConditionalWhere(
                condition: request.Active.HasValue,
                predicate: role => role.IsActive == request.Active
            )
            // The start of the name, ignoring case: ToLower on both sides, as the providers compare text differently.
            .ConditionalWhere(
                condition: !string.IsNullOrWhiteSpace(request.Q),
                predicate: role => role.Name.ToLower().StartsWith(request.Q!.Trim().ToLower()));

        (PageQuery<Role> page, PagingErrors.InvalidCursor? error) = await query
            .PageAsync(
                request: request,
                cursors: cursors,
                idSelector: role => role.Id,
                cancellationToken: cancellationToken);

        if (error is PagingErrors.InvalidCursor)
            return error;

        RoleViewModel[] roles = await page.Rows
            .ProjectToRoleViewModel()
            .ToArrayAsync(cancellationToken);

        return page.ToPage(roles, role => role.Id);
    }
}
