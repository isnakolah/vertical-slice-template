using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

using ToggleOrganizationFeatureOutcome = Outcome<
    Ok<string>,
    FeatureErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

[Authorize]
[UpdateCommand(
    route: Routes.Features.ToggleOrganization,
    summary: "Toggles a feature for a specific organization.",
    description: "Sets the organization's override state for the feature to enabled or disabled. Does not affect user-level overrides or the system default."
)]
public sealed record ToggleOrganizationFeatureCommand(
        [FromRoute] FeatureId FeatureId,
        [FromRoute] OrganizationId OrganizationId,
        [FromQuery] bool TargetState
    );

public sealed class ToggleOrganizationFeatureCommandHandler(
        IApplicationDbContext dbContext,
        IEventPublisher publisher
    ) : IRequestHandler<ToggleOrganizationFeatureCommand, ToggleOrganizationFeatureOutcome>
{
    public async Task<ToggleOrganizationFeatureOutcome> HandleAsync(
        ToggleOrganizationFeatureCommand request, CancellationToken cancellationToken)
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
                && featureOverride.OrganizationId == request.OrganizationId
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

        await publisher.Publish(new InvalidateOrganizationCacheEvent(request.OrganizationId), cancellationToken);

        return TypedResults.Ok($"Feature has been {(request.TargetState ? "enabled" : "disabled")} for organization");
    }
}
