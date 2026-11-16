using VerticalSlice.Api.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

// TODO: Only system admin can pull this information
[Authorize]
[Query(
    route: Routes.Features.GetOrganization,
    summary: "Retrieve an organization's active feature set for the current user.",
    description: "Fetches all currently active and enabled feature overrides associated with the specified organization and logged-in user. The results are grouped by feature category for easier consumption by clients."
)]
public sealed record GetOrganizationFeaturesQuery(
        [FromRoute] OrganizationID OrganizationID
    ) : IHttpRequest<IDictionary<string, IEnumerable<FeatureGetDTO>>>;

public sealed class GetOrganizationFeaturesQueryHandler(
        IApplicationDbContext dbContext,
        IDateTimeService dateTimeService,
        IMapper mapper
    ) : IHttpRequestHandler<GetOrganizationFeaturesQuery, IDictionary<string, IEnumerable<FeatureGetDTO>>>
{
    public async Task<ApiResponse<IDictionary<string, IEnumerable<FeatureGetDTO>>>> Handle(GetOrganizationFeaturesQuery request, CancellationToken cancellationToken)
    {
        var adminUserId = await dbContext
            .GetQueryable<OrganizationUser>()
            .Where(orgUser => orgUser.OrganizationID == request.OrganizationID)
            .OrderBy(orgUser => orgUser.CreatedOn)
            .Select(orgUser => orgUser.User.ID)
            .FirstOrDefaultAsync(cancellationToken);

        var features = await dbContext
            .GetQueryable<FeatureOverride>()
            .AsSplitQuery()
            .Where(featureOverride =>
                featureOverride.UserID == adminUserId
                && (featureOverride.StartsOnUtc != null && featureOverride.StartsOnUtc <= dateTimeService.UtcNow)
                && (featureOverride.EndsOnUtc == null || featureOverride.EndsOnUtc >= dateTimeService.UtcNow)
            )
            .ProjectTo<FeatureGetDTO>(mapper.ConfigurationProvider)
            .ToArrayAsync(cancellationToken);

        var groupedFeatures = features
            .Select(feature =>
            {
                feature.Group = feature.Name.Split('.').Skip(1).First();
                return feature;
            })
            .GroupBy(feature => feature.Group)
            .ToDictionary(feature => feature.Key, feature => feature.AsEnumerable());

        return ApiResult.Ok<IDictionary<string, IEnumerable<FeatureGetDTO>>>(groupedFeatures);
    }
}
