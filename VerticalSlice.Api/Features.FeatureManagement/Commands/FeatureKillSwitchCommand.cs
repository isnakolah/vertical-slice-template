using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.FeatureManagement.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

using FeatureKillSwitchOutcome = Outcome<
    FeatureSwitchState,
    FeatureErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[UpdateCommand(
    route: Routes.Features.KillSwitch,
    summary: "Set a feature's global state",
    description: "Turns the feature on or off across the system with { \"enabled\": bool }, and returns its global state. With \"forceOverrides\": true, every organization and user override is set to the same state, so nothing overrides it. Setting the state it already has succeeds, so the call is safe to retry."
)]
public sealed record FeatureKillSwitchCommand(
        [FromRoute] FeatureId FeatureId,
        [FromBody] FeatureSwitchDTO State
    );

public sealed class FeatureKillSwitchCommandHandler(
        IApplicationDbContext dbContext,
        IEventPublisher publisher
    ) : IRequestHandler<FeatureKillSwitchCommand, FeatureKillSwitchOutcome>
{
    public async Task<FeatureKillSwitchOutcome> HandleAsync(
        FeatureKillSwitchCommand request, CancellationToken cancellationToken)
    {
        bool enabled = request.State.Enabled.GetValueOrDefault();

        (Feature feature, FeatureErrors.NotFound? error) = await dbContext
            .GetQueryable<Feature>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.FeatureId,
                onMissing: () => new FeatureErrors.NotFound(request.FeatureId),
                cancellationToken: cancellationToken);

        if (error is FeatureErrors.NotFound)
            return error;

        // The target state already holds and no override is to be forced: nothing to save.
        if (feature.IsEnabled == enabled && !request.State.ForceOverrides)
            return SwitchOf(feature);

        feature.SetEnabled(enabled);

        if (request.State.ForceOverrides)
        {
            // Loaded and saved with the feature, so the switch and its overrides change together or not at all.
            FeatureOverride[] overrides = await dbContext
                .GetQueryable<FeatureOverride>()
                .Where(featureOverride =>
                    featureOverride.FeatureId == request.FeatureId
                    && featureOverride.IsEnabled != enabled)
                .ToArrayAsync(cancellationToken);

            foreach (FeatureOverride featureOverride in overrides)
                featureOverride.SetEnabled(enabled);
        }

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // The feature or an override was changed by another request since it was read.
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        await publisher.Publish(new InvalidateSystemWideCacheEvent(), cancellationToken);

        return SwitchOf(feature);
    }

    private static FeatureSwitchState SwitchOf(Feature feature) => new()
    {
        FeatureId = feature.Id,
        Enabled = feature.IsEnabled,
        UpdatedAt = feature.LastUpdatedOn ?? feature.CreatedOn,
    };
}
