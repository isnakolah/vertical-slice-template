using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Organizations.ViewModels;

namespace VerticalSlice.Api.Features.Organizations.Queries;

using OrganizationGetListOutcome = Outcome<
    Page<OrganizationViewModel>,
    PagingErrors.InvalidCursor,
    RequestErrors.Invalid>;

/// <summary>List organizations</summary>
/// <remarks>
/// Returns a page of the organizations you can see (those you're an active member of, unless suspended; every one, for a
/// system admin) as { <see cref="Page{T}.Data"/>, <see cref="Page{T}.NextCursor"/> }. Pass <see cref="Page{T}.NextCursor"/>
/// back as <paramref name="Cursor"/> for the next page; it's left out on the last page. Filter by <paramref name="Status"/>
/// and by <paramref name="Q"/>, which matches any part of the name, ignoring case. <paramref name="Sort"/> is
/// <see cref="OrganizationViewModel.Name"/> or <see cref="OrganizationViewModel.CreatedAt"/>, with a leading '-' for
/// descending (default <see cref="OrganizationViewModel.Name"/>). <paramref name="Limit"/> is at least 1 (default
/// <see cref="Paging.DefaultLimit"/>); more than <see cref="Paging.MaxLimit"/> is lowered to <see cref="Paging.MaxLimit"/>.
/// </remarks>
/// <param name="Status"><see cref="OrganizationStatus"/>. Leave it out for all of them.</param>
[Authorize]
[FeatureFlag(FeatureKeys.Organizations.GetList, FeatureKind.Operational)]
[Query(Routes.Organizations.Collection)]
public sealed record OrganizationGetListQuery(
        [FromQuery] string? Status = null,
        [FromQuery] string? Q = null,
        [FromQuery] string? Cursor = null,
        [FromQuery] int? Limit = null,
        [FromQuery] string? Sort = null
    ) : IPagedRequest<OrganizationGetListQuery, Organization>, IHasRequestPromises<OrganizationGetListQuery>
{
    public static void Promises(RequestPromises<OrganizationGetListQuery> it) => it
        .IsSentBy(Audience.SignedIn)
        .Lists<Organization>(seenBy: Audience.ItsMembers | Audience.SystemAdmins);

    public static SortKeys<Organization> Sorts { get; } = SortKeys.From(OrganizationViewModel.Projection)
        .AddDefault(organization => organization.Name)
        .Add(organization => organization.CreatedAt);

    public void Validate(Rules rules)
    {
        rules.Paging(this);

        rules.For(Status).OneOf<OrganizationStatus>();
    }
}

public sealed class OrganizationGetListQueryHandler(
        ICurrentUserAccess access,
        ICursorCodec cursors
    ) : IRequestHandler<OrganizationGetListQuery, OrganizationGetListOutcome>
{
    public async Task<OrganizationGetListOutcome> HandleAsync(OrganizationGetListQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

        IQueryable<Organization> query = visibleOrganizations
            .ConditionalWhere(
                condition: Enum.TryParse(request.Status, out OrganizationStatus status),
                predicate: org => org.Status == status)
            .ConditionalWhere(
                condition: !string.IsNullOrWhiteSpace(request.Q),
                predicate: org => org.Name.ToLower().Contains(request.Q!.Trim().ToLower()));

        (PageQuery<Organization> page, PagingErrors.InvalidCursor? invalidCursorError) = await query
            .PageAsync(
                request: request,
                cursors: cursors,
                idSelector: org => org.Id,
                cancellationToken: cancellationToken);

        if (invalidCursorError is PagingErrors.InvalidCursor)
            return invalidCursorError;

        OrganizationViewModel[] organizations = await page.Rows
            .ProjectToOrganizationViewModel()
            .ToArrayAsync(cancellationToken);

        return page.ToPage(organizations, org => org.Id);
    }
}
