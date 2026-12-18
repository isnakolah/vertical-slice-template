using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Organizations.ViewModels;

namespace VerticalSlice.Api.Features.Organizations.Queries;

using OrganizationMemberGetListOutcome = Outcome<
    Page<OrganizationMemberViewModel>,
    OrganizationErrors.NotFound,
    PagingErrors.InvalidCursor,
    RequestErrors.Invalid>;

/// <summary>List an organization's members</summary>
/// <remarks>
/// Returns a page of the organization's memberships, your own included, as
/// { <see cref="Page{T}.Data"/>, <see cref="Page{T}.NextCursor"/> }. Pass <see cref="Page{T}.NextCursor"/> back as
/// <paramref name="Cursor"/> for the next page; it's left out on the last page. Filter by <paramref name="Status"/>:
/// <see cref="OrganizationUserStatus"/>; leave it out for all of them. <paramref name="Sort"/> is
/// <see cref="OrganizationMemberViewModel.CreatedAt"/> or <see cref="OrganizationMemberViewModel.LastName"/>, with a
/// leading '-' for descending (default <see cref="OrganizationMemberViewModel.CreatedAt"/>, oldest first).
/// <paramref name="Limit"/> is at least 1 (default <see cref="Paging.DefaultLimit"/>); more than
/// <see cref="Paging.MaxLimit"/> is lowered to <see cref="Paging.MaxLimit"/>. Needs an active member of the organization,
/// or a system admin. Another organization is a <see cref="OrganizationErrors.NotFound">404</see>, the same as one that
/// doesn't exist. 
/// </remarks>
/// <param name="Status"><see cref="OrganizationUserStatus"/>. Leave it out for all of them.</param>
[Authorize]
[FeatureFlag(FeatureKeys.Organizations.GetMemberList, FeatureKind.Operational)]
[Query(Routes.Organizations.Members)]
public sealed record OrganizationMemberGetListQuery(
        [FromRoute] OrganizationId OrganizationId,
        [FromQuery] string? Status = null,
        [FromQuery] string? Cursor = null,
        [FromQuery] int? Limit = null,
        [FromQuery] string? Sort = null
    ) : IPagedRequest<OrganizationMemberGetListQuery, OrganizationUser>, IHasRequestPromises<OrganizationMemberGetListQuery>
{
    public static void Promises(RequestPromises<OrganizationMemberGetListQuery> it) => it
        .IsAbout<Organization>().SeenBy(Audience.ItsMembers | Audience.SystemAdmins).OthersGet<OrganizationErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers | Audience.SystemAdmins)
        .Reads();

    public static SortKeys<OrganizationUser> Sorts { get; } = SortKeys
        .From(OrganizationMemberViewModel.Projection)
        .AddDefault(member => member.CreatedAt)
        .Add(member => member.LastName);

    public void Validate(Rules rules)
    {
        Paging.Validate(rules, this);

        // By name only: Enum.TryParse would also take a number.
        rules.For(Status).Must(
            condition: Status is null || Enum.GetNames<OrganizationUserStatus>().Contains(Status),
            message: "must be Pending, Active, Inactive or Suspended");
    }
}

public sealed class OrganizationMemberGetListQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access,
        ICursorCodec cursors
    ) : IRequestHandler<OrganizationMemberGetListQuery, OrganizationMemberGetListOutcome>
{
    public async Task<OrganizationMemberGetListOutcome> HandleAsync(OrganizationMemberGetListQuery request, CancellationToken cancellationToken)
    {
        // An organization you're not an active member of: the same 404 as one that doesn't exist.
        IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

        bool organizationVisible = await visibleOrganizations
            .AnyAsync(organization => organization.Id == request.OrganizationId, cancellationToken);

        if (!organizationVisible)
            return new OrganizationErrors.NotFound(request.OrganizationId);

        IQueryable<OrganizationUser> query = dbContext
            .GetQueryable<OrganizationUser>()
            .Where(orgUser => orgUser.OrganizationId == request.OrganizationId)
            .ConditionalWhere(
                condition: Enum.TryParse(request.Status, out OrganizationUserStatus status),
                predicate: orgUser => orgUser.Status == status);

        (PageQuery<OrganizationUser> page, PagingErrors.InvalidCursor? error) = await query
            .PageAsync(
                request: request,
                cursors: cursors,
                idSelector: orgUser => orgUser.Id,
                cancellationToken: cancellationToken);

        if (error is PagingErrors.InvalidCursor)
            return error;

        OrganizationMemberViewModel[] members = await page.Rows
            .ProjectToOrganizationMemberViewModel()
            .ToArrayAsync(cancellationToken);

        return page.ToPage(members, member => member.Id);
    }
}
