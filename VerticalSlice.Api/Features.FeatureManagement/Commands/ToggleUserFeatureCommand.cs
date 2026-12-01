using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Features.ToggleUser,
    summary: "Toggles a feature for a specific user.",
    description: "Sets the user's override state for the feature to enabled or disabled. Does not affect organization-level overrides or the system default."
)]
public sealed record ToggleUserFeatureCommand(
        [FromRoute] FeatureId FeatureId,
        [FromRoute] ApplicationUserId UserId,
        [FromQuery] bool TargetState
    ) : IHttpRequest;
    
public sealed class ToggleUserFeatureCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService,
        IDateTimeService dateTimeService,
        IEventPublisher publisher
    ) : IHttpRequestHandler<ToggleUserFeatureCommand>
{
    public async Task<IResult> HandleAsync(ToggleUserFeatureCommand request, CancellationToken cancellationToken)
    {
        var feature = await dbContext
            .GetQueryable<Feature>()
            .FirstOrDefaultAsync(
                feature => feature.Id == request.FeatureId, 
                cancellationToken);

        if (feature is null)
        {
            throw new EntityNotFoundException(typeof(Feature), request.FeatureId);
        }

        if (feature.IsEnabled == request.TargetState)
        {
            return Results.Ok($"No change: feature already {(feature.IsEnabled ? "enabled" : "disabled")}.");
        }

        await dbContext
            .GetQueryable<FeatureOverride>()
            .Where(featOverride => 
                featOverride.FeatureId == request.FeatureId 
                && featOverride.UserId == request.UserId
                && featOverride.IsEnabled != request.TargetState)
            .ExecuteUpdateAsync(
                propertyCalls => propertyCalls
                    .SetProperty(featureOverride => featureOverride.IsEnabled, _ => request.TargetState)
                    .SetProperty(featureOverride => featureOverride.LastUpdatedOn, _ => dateTimeService.UtcNow)
                    .SetProperty(featureOverride => featureOverride.LastUpdatedById, _ => currentUserService.UserId),
                cancellationToken);

        await publisher.Publish(new InvalidateUserCacheEvent(request.UserId), cancellationToken);

        return Results.Ok($"Feature has been {(request.TargetState ? "enabled" : "disabled")} for organization");
    }
}