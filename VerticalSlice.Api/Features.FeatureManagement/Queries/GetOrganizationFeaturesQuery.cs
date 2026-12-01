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

// TODO: Only system admin can pull this information
[Authorize]
[Query(
    route: Routes.Features.GetOrganization,
    summary: "Retrieve an organization's active feature set for the current user.",
    description: "Fetches all currently active and enabled feature overrides associated with the specified organization and logged-in user. The results are grouped by feature category for easier consumption by clients."
)]
public sealed record GetOrganizationFeaturesQuery(
        [FromRoute] OrganizationId OrganizationId
    );

public sealed class GetOrganizationFeaturesQueryHandler(
        IApplicationDbContext dbContext,
        IDateTimeService dateTimeService
    ) : IRequestHandler<GetOrganizationFeaturesQuery, GetOrganizationFeaturesOutcome>
{
    public async Task<GetOrganizationFeaturesOutcome> HandleAsync(
        GetOrganizationFeaturesQuery request, CancellationToken cancellationToken)
    {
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
