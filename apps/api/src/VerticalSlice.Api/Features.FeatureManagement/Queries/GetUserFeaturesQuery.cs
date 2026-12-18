using VerticalSlice.Api.Features.UserManagement;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

using GetUserFeaturesOutcome = Outcome<
    IDictionary<string, IEnumerable<FeatureViewModel>>,
    UserErrors.NotFound>;

/// <summary>Get a user's active features</summary>
/// <remarks>
/// Returns the user's enabled, in-date feature overrides, grouped by feature area. You can read your own, as
/// <see cref="GetCurrentUserFeaturesQuery"/> does; someone else's needs an admin of an organization they belong to, or a
/// system admin. A user you can see but don't manage is a <see cref="RequestErrors.Forbidden">403</see>, anyone else a
/// <see cref="UserErrors.NotFound">404</see>.
/// </remarks>
[Authorize]
[Query(Routes.Features.User)]
public sealed record GetUserFeaturesQuery(
        [FromRoute] ApplicationUserId UserId
    ) : ISelfOrAdminRequest, IControlPlaneRequest, IHasRequestPromises<GetUserFeaturesQuery>
{
    public static void Promises(RequestPromises<GetUserFeaturesQuery> it) => it
        .IsAbout<ApplicationUser>().SeenBy(Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins).OthersGet<UserErrors.NotFound>()
        .IsSentBy(Audience.Itself | Audience.ItsAdmins | Audience.SystemAdmins)
        .Reads();
}

public sealed class GetUserFeaturesQueryHandler(
        IDateTimeService dateTimeService,
        IApplicationDbContext dbContext
    ) : IRequestHandler<GetUserFeaturesQuery, GetUserFeaturesOutcome>
{
    public async Task<GetUserFeaturesOutcome> HandleAsync(
        GetUserFeaturesQuery request, CancellationToken cancellationToken)
    {
        // Without this, a user who doesn't exist would look like one with no features.
        // An existence check: loading the whole user would read every column for nothing.
        bool userExists = await dbContext
            .GetQueryable<ApplicationUser>()
            .AnyAsync(user => user.Id == request.UserId, cancellationToken);

        if (!userExists)
            return new UserErrors.NotFound(request.UserId);

        DateTime now = dateTimeService.UtcNow;

        // The user's own overrides, in their [StartsOnUtc, EndsOnUtc) window, the one the feature gate uses.
        FeatureViewModel[] features = await dbContext
            .GetQueryable<FeatureOverride>()
            .AsSplitQuery()
            .Where(featureOverride =>
                featureOverride.Scope == FeatureScope.User
                && featureOverride.UserId == request.UserId
                && !featureOverride.Feature.IsDeprecated
                && (featureOverride.StartsOnUtc == null || featureOverride.StartsOnUtc <= now)
                && (featureOverride.EndsOnUtc == null || featureOverride.EndsOnUtc > now)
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
