using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

using ToggleUserFeatureOutcome = Outcome<
    Ok<string>,
    FeatureErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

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
    );

public sealed class ToggleUserFeatureCommandHandler(
        IApplicationDbContext dbContext,
        IEventPublisher publisher
    ) : IRequestHandler<ToggleUserFeatureCommand, ToggleUserFeatureOutcome>
{
    public async Task<ToggleUserFeatureOutcome> HandleAsync(
        ToggleUserFeatureCommand request, CancellationToken cancellationToken)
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

        FeatureOverride[] overrides = await dbContext
            .GetQueryable<FeatureOverride>()
            .Where(featureOverride =>
                featureOverride.FeatureId == request.FeatureId
                && featureOverride.UserId == request.UserId
                && featureOverride.IsEnabled != request.TargetState)
            .ToArrayAsync(cancellationToken);

        foreach (FeatureOverride featureOverride in overrides)
            featureOverride.SetEnabled(request.TargetState);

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

        await publisher.Publish(new InvalidateUserCacheEvent(request.UserId), cancellationToken);

        return TypedResults.Ok($"Feature has been {(request.TargetState ? "enabled" : "disabled")} for user");
    }
}
