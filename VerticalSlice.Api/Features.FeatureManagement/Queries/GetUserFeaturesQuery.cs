using VerticalSlice.Api.Features.UserManagement;
using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

using GetUserFeaturesOutcome = Outcome<
    IDictionary<string, IEnumerable<FeatureViewModel>>,
    UserErrors.NotFound>;

[Authorize]
[Query(
    route: Routes.Features.User,
    summary: "Get a user's active features",
    description: "Returns the user's enabled, in-date feature overrides, grouped by feature area. You can read your own, as /features/me does; someone else's needs an admin of an organization they belong to, or a system admin. A user you can see but don't manage is a 403, anyone else a 404."
)]
public sealed record GetUserFeaturesQuery(
        [FromRoute] ApplicationUserId UserId
    ) : ISelfOrAdminRequest;

public sealed class GetUserFeaturesQueryHandler(
        IDateTimeService dateTimeService,
        IApplicationDbContext dbContext
    ) : IRequestHandler<GetUserFeaturesQuery, GetUserFeaturesOutcome>
{
    public async Task<GetUserFeaturesOutcome> HandleAsync(
        GetUserFeaturesQuery request, CancellationToken cancellationToken)
    {
        // Without this, a user who doesn't exist would look like one with no features.
        (ApplicationUser _, UserErrors.NotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            .AsNoTracking()
            .FirstOrErrorAsync(
                predicate: user => user.Id == request.UserId,
                onMissing: () => new UserErrors.NotFound(request.UserId),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

        FeatureViewModel[] features = await dbContext
            .GetQueryable<FeatureOverride>()
            .AsSplitQuery()
            .Where(featureOverride =>
                featureOverride.UserId == request.UserId
                && (featureOverride.StartsOnUtc != null && featureOverride.StartsOnUtc <= dateTimeService.UtcNow)
                && (featureOverride.EndsOnUtc == null || featureOverride.EndsOnUtc >= dateTimeService.UtcNow)
            )
            .ProjectToFeatureViewModel()
            .ToArrayAsync(cancellationToken);

        return features.GroupByArea();
    }
}

public sealed class CurrentUserFeaturesKeyBuilder(
        ICurrentUserService currentUser,
        ICacheVersionStore cacheVersions
    ) : ICacheKeyBuilder<GetUserFeaturesQuery>
{
    public TimeSpan Ttl => TimeSpan.FromMinutes(5);

    // Keyed by the user asked about, so one user's features are never answered from another's entry.
    public ValueTask<string> BuildAsync(GetUserFeaturesQuery request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(cacheVersions.GetCurrentVersion(request.UserId, currentUser.OrganizationId, "features"));
    }
}
