using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Features.ToggleKillSwitch,
    summary: "Globally toggles a feature's enabled state.",
    description: "Enables or disables a feature across the entire system. Optionally propagates the new state to all overrides when ForceOverridesState is true."
)]
public sealed record FeatureKillSwitchCommand(
        [FromRoute] FeatureId FeatureId,
        [FromQuery] bool TargetState,
        [FromQuery] bool ForceOverridesState = false
    ) : IHttpRequest;
    
public sealed class FeatureKillSwitchCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService,
        IDateTimeService dateTimeService, 
        IEventPublisher publisher
    ) : IHttpRequestHandler<FeatureKillSwitchCommand>
{
    public async Task<IResult> HandleAsync(FeatureKillSwitchCommand request, CancellationToken cancellationToken)
    {
        var feature = await dbContext
            .GetQueryable<Feature>()
            .FirstOrDefaultAsync(feature => feature.Id == request.FeatureId, cancellationToken);

        if (feature is null)
        {
            throw new EntityNotFoundException(typeof(Feature), request.FeatureId);
        }

        if (feature.IsEnabled == request.TargetState)
        {
            return Results.Ok($"No change: feature already {(feature.IsEnabled ? "enabled" : "disabled")}.");
        }

        if (request.TargetState)
        {
            feature.Enable();
        }
        else
        {
            feature.Disable();
        }

        if (request.ForceOverridesState)
        {
            await dbContext
                .GetQueryable<FeatureOverride>()
                .Where(featOverride => 
                    featOverride.FeatureId == request.FeatureId 
                    && featOverride.IsEnabled != request.TargetState)
                .ExecuteUpdateAsync(
                    propertyCalls => propertyCalls
                        .SetProperty(featureOverride => featureOverride.IsEnabled, _ => request.TargetState)
                        .SetProperty(featureOverride => featureOverride.LastUpdatedOn, _ => dateTimeService.UtcNow)
                        .SetProperty(featureOverride => featureOverride.LastUpdatedById, _ => currentUserService.UserId),
                    cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await publisher.Publish(new InvalidateSystemWideCacheEvent(), cancellationToken);

        return Results.Ok($"Feature has been {(request.TargetState ? "enabled" : "disabled")}{(request.ForceOverridesState ? " everywhere" : string.Empty)}.");
    }
}
