using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.Organizations;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

using GetOrganizationFeaturesOutcome = Outcome<
    IDictionary<string, IEnumerable<FeatureViewModel>>,
    OrganizationErrors.NotFound>;

/// <summary>Get an organization's active features</summary>
/// <remarks>
/// Returns the organization's enabled, in-date feature overrides, grouped by feature area. An organization you're not a
/// member of is a <see cref="OrganizationErrors.NotFound">404</see>, the same as one that doesn't exist; a system admin can
/// read any.
/// </remarks>
[Authorize]
[Query(Routes.Features.Organization)]
public sealed record GetOrganizationFeaturesQuery(
        [FromRoute] OrganizationId OrganizationId
    ) : IControlPlaneRequest, IHasRequestPromises<GetOrganizationFeaturesQuery>
{
    public static void Promises(RequestPromises<GetOrganizationFeaturesQuery> it) => it
        .IsAbout<Organization>().SeenBy(Audience.ItsMembers | Audience.SystemAdmins).OthersGet<OrganizationErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers | Audience.SystemAdmins)
        .Reads();
}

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

        // No member means no organization: without this check it would look like one with no features.
        bool hasMembers = await dbContext
            .GetQueryable<OrganizationUser>()
            .AnyAsync(organizationUser => organizationUser.OrganizationId == request.OrganizationId, cancellationToken);

        if (!hasMembers)
            return new OrganizationErrors.NotFound(request.OrganizationId);

        DateTime now = dateTimeService.UtcNow;

        // The organization's own overrides, in their [StartsOnUtc, EndsOnUtc) window, the one the feature gate uses.
        FeatureViewModel[] features = await dbContext
            .GetQueryable<FeatureOverride>()
            .AsSplitQuery()
            .Where(featureOverride =>
                featureOverride.Scope == FeatureScope.Organization
                && featureOverride.OrganizationId == request.OrganizationId
                && !featureOverride.Feature.IsDeprecated
                && (featureOverride.StartsOnUtc == null || featureOverride.StartsOnUtc <= now)
                && (featureOverride.EndsOnUtc == null || featureOverride.EndsOnUtc > now)
            )
            .ProjectToFeatureViewModel()
            .ToArrayAsync(cancellationToken);

        return features.GroupByArea();
    }
}
