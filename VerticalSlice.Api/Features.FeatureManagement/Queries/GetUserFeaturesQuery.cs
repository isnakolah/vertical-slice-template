using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

// TODO: Only system admin can pull this information
[Authorize]
[Query(
    route: Routes.Features.GetUser,
    summary: "Get user's with id active features.",
    description: "Returns enabled, in-date feature overrides for the user's id, grouped by feature name."
)]
public sealed record GetUserFeaturesQuery(
        [FromRoute] ApplicationUserId UserId
    ) : IHttpRequest<IDictionary<string, IEnumerable<FeatureGetDto>>>;

public sealed class GetUserFeaturesQueryHandler(
        IDateTimeService dateTimeService,
        IApplicationDbContext dbContext,
        IMapper mapper
    ) : IHttpRequestHandler<GetUserFeaturesQuery, IDictionary<string, IEnumerable<FeatureGetDto>>>
{
    public async Task<ApiResponse<IDictionary<string, IEnumerable<FeatureGetDto>>>> Handle(GetUserFeaturesQuery request, CancellationToken cancellationToken)
    {
        var features = await dbContext
            .GetQueryable<FeatureOverride>()
            .AsSplitQuery()
            .Where(featureOverride => 
                featureOverride.UserId == request.UserId
                && (featureOverride.StartsOnUtc != null && featureOverride.StartsOnUtc <= dateTimeService.UtcNow)
                && (featureOverride.EndsOnUtc == null || featureOverride.EndsOnUtc >= dateTimeService.UtcNow)
            )
            .ProjectTo<FeatureGetDto>(mapper.ConfigurationProvider)
            .ToArrayAsync(cancellationToken);

        var groupedFeatures = features
            .Select(feature =>
            {
                feature.Group = feature.Name.Split('.').Skip(1).First();
                return feature;
            })
            .GroupBy(feature => feature.Group)
            .ToDictionary(feature => feature.Key, feature => feature.AsEnumerable());

        return ApiResult.Ok<IDictionary<string, IEnumerable<FeatureGetDto>>>(groupedFeatures);
    }
}

public sealed class CurrentUserFeaturesKeyBuilder(
        ICurrentUserService currentUser,
        ICacheVersionStore cacheVersions
    ) : ICacheKeyBuilder<GetUserFeaturesQuery>
{
    public TimeSpan Ttl => TimeSpan.FromMinutes(5);

    public ValueTask<string> BuildAsync(GetUserFeaturesQuery request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(cacheVersions.GetCurrentVersion(currentUser.UserId, currentUser.OrganizationId, "features"));
    }
}