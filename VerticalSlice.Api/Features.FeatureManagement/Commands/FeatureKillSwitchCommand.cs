using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

using FeatureKillSwitchOutcome = Outcome<
    Ok<string>,
    FeatureErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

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
    );

public sealed class FeatureKillSwitchCommandHandler(
        IApplicationDbContext dbContext,
        IEventPublisher publisher
    ) : IRequestHandler<FeatureKillSwitchCommand, FeatureKillSwitchOutcome>
{
    public async Task<FeatureKillSwitchOutcome> HandleAsync(
        FeatureKillSwitchCommand request, CancellationToken cancellationToken)
    {
        (Feature feature, FeatureErrors.NotFound? error) = await dbContext
            .GetQueryable<Feature>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.FeatureId,
                onMissing: () => new FeatureErrors.NotFound(request.FeatureId),
                cancellationToken: cancellationToken);

        if (error is FeatureErrors.NotFound)
            return error;

        if (feature.IsEnabled == request.TargetState)
            return TypedResults.Ok($"No change: feature already {(feature.IsEnabled ? "enabled" : "disabled")}.");

        feature.SetEnabled(request.TargetState);

        if (request.ForceOverridesState)
        {
            // Loaded and saved with the feature, so the switch and its overrides change together or not at all.
            FeatureOverride[] overrides = await dbContext
                .GetQueryable<FeatureOverride>()
                .Where(featureOverride =>
                    featureOverride.FeatureId == request.FeatureId
                    && featureOverride.IsEnabled != request.TargetState)
                .ToArrayAsync(cancellationToken);

            foreach (FeatureOverride featureOverride in overrides)
                featureOverride.SetEnabled(request.TargetState);
        }

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Overrides carry a row version: one was changed by another request since it was read.
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        await publisher.Publish(new InvalidateSystemWideCacheEvent(), cancellationToken);

        return TypedResults.Ok($"Feature has been {(request.TargetState ? "enabled" : "disabled")}{(request.ForceOverridesState ? " everywhere" : string.Empty)}.");
    }
}
