using VerticalSlice.Api.Features.FeatureManagement.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

using FeatureKillSwitchOutcome = Outcome<
    FeatureKillSwitchState,
    FeatureErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[UpdateCommand(
    route: Routes.Features.KillSwitch,
    summary: "Set a feature's kill switch",
    description: "With { \"active\": true }, turns the feature off for everyone at once, whatever any organization's or user's state says. With false, what they say applies again: the switch never changes them. Returns the switch's state. Only a system admin can use it; anyone else gets a 403. Setting the state it already has succeeds, so the call is safe to retry."
)]
public sealed record FeatureKillSwitchCommand(
        [FromRoute] FeatureId FeatureId,
        [FromBody] FeatureKillSwitchDTO State
    ) : ISystemAdminRequest, IControlPlaneRequest;

public sealed class FeatureKillSwitchCommandHandler(
        IApplicationDbContext dbContext,
        IFeatureSnapshotLoader flags,
        IEventPublisher publisher
    ) : IRequestHandler<FeatureKillSwitchCommand, FeatureKillSwitchOutcome>
{
    public async Task<FeatureKillSwitchOutcome> HandleAsync(
        FeatureKillSwitchCommand request, CancellationToken cancellationToken)
    {
        bool active = request.State.Active.GetValueOrDefault();

        (Feature feature, FeatureErrors.NotFound? error) = await dbContext
            .GetQueryable<Feature>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.FeatureId,
                onMissing: () => new FeatureErrors.NotFound(request.FeatureId),
                cancellationToken: cancellationToken);

        if (error is FeatureErrors.NotFound)
            return error;

        // The target state already holds: nothing to save.
        if (feature.IsKillSwitch == active)
            return StateOf(feature);

        feature.SetKillSwitch(active);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // The feature was changed by another request since it was read.
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        // The save gave the version row a new token, so every server picks the change up at its next poll. Reloading
        // here applies it on this server from the next request.
        await flags.ReloadAsync(cancellationToken);
        await publisher.Publish(new InvalidateSystemWideCacheEvent(), cancellationToken);

        return StateOf(feature);
    }

    private static FeatureKillSwitchState StateOf(Feature feature) => new()
    {
        FeatureId = feature.Id,
        Active = feature.IsKillSwitch,
        UpdatedAt = feature.LastUpdatedOn ?? feature.CreatedOn,
    };
}
