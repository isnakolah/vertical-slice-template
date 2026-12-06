using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Organizations;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
using VerticalSlice.Api.Features.UserManagement.Entities;
namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

using GetOrganizationFeaturesOutcome = Outcome<
    IDictionary<string, IEnumerable<FeatureViewModel>>,
    OrganizationErrors.NotFound>;

[Authorize]
[Query(
    route: Routes.Features.Organization,
    summary: "Get an organization's active features",
    description: "Returns the organization's enabled, in-date feature overrides, grouped by feature area. An organization you're not a member of is a 404, the same as one that doesn't exist; a system admin can read any."
)]
public sealed record GetOrganizationFeaturesQuery(
        [FromRoute] OrganizationId OrganizationId
    );

public sealed class GetOrganizationFeaturesQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access,
        IDateTimeService dateTimeService
    ) : IRequestHandler<GetOrganizationFeaturesQuery, GetOrganizationFeaturesOutcome>
{
    public async Task<GetOrganizationFeaturesOutcome> HandleAsync(
        GetOrganizationFeaturesQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

        bool organizationVisible = await visibleOrganizations
            .AnyAsync(organization => organization.Id == request.OrganizationId, cancellationToken);

        if (!organizationVisible)
            return new OrganizationErrors.NotFound(request.OrganizationId);

        // The organization's overrides are kept on its first member, its admin. No member means no organization:
        // without this check it would look like one with no features.
        (ApplicationUser admin, OrganizationErrors.NotFound? error) = await dbContext
            .GetQueryable<OrganizationUser>()
            .AsNoTracking()
            .Where(organizationUser => organizationUser.OrganizationId == request.OrganizationId)
            .OrderBy(organizationUser => organizationUser.CreatedOn)
            .Select(organizationUser => organizationUser.User)
            .FirstOrErrorAsync(
                predicate: _ => true,
                onMissing: () => new OrganizationErrors.NotFound(request.OrganizationId),
                cancellationToken: cancellationToken);

        if (error is OrganizationErrors.NotFound)
            return error;

        FeatureViewModel[] features = await dbContext
            .GetQueryable<FeatureOverride>()
            .AsSplitQuery()
            .Where(featureOverride =>
                featureOverride.UserId == admin.Id
                && (featureOverride.StartsOnUtc != null && featureOverride.StartsOnUtc <= dateTimeService.UtcNow)
                && (featureOverride.EndsOnUtc == null || featureOverride.EndsOnUtc >= dateTimeService.UtcNow)
            )
            .ProjectToFeatureViewModel()
            .ToArrayAsync(cancellationToken);

        return features.GroupByArea();
    }
}
