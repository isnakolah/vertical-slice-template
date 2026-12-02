using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.FeatureManagement.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
using VerticalSlice.Api.Features.UserManagement;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

using ToggleUserFeatureOutcome = Outcome<
    FeatureOverrideState,
    FeatureErrors.NotFound,
    UserErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[UpdateCommand(
    route: Routes.Features.UserState,
    summary: "Set a feature's state for a user",
    description: "Turns the feature on or off for one user with { \"enabled\": bool }, overriding the global and organization state for them, and returns the user's state. Setting the state the user already has succeeds, so the call is safe to retry."
)]
public sealed record ToggleUserFeatureCommand(
        [FromRoute] FeatureId FeatureId,
        [FromRoute] ApplicationUserId UserId,
        [FromBody] FeatureStateDTO State
    );

public sealed class ToggleUserFeatureCommandHandler(
        IApplicationDbContext dbContext,
        IDateTimeService clock,
        IEventPublisher publisher
    ) : IRequestHandler<ToggleUserFeatureCommand, ToggleUserFeatureOutcome>
{
    public async Task<ToggleUserFeatureOutcome> HandleAsync(
        ToggleUserFeatureCommand request, CancellationToken cancellationToken)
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

        bool userExists = await dbContext
            .GetQueryable<ApplicationUser>()
            .AnyAsync(user => user.Id == request.UserId, cancellationToken);

        if (!userExists)
            return new UserErrors.NotFound(request.UserId);

        FeatureOverride[] overrides = await dbContext
            .GetQueryable<FeatureOverride>()
            .Where(featureOverride =>
                featureOverride.FeatureId == feature.Id
                && featureOverride.Scope == FeatureScope.User
                && featureOverride.UserId == request.UserId)
            .ToArrayAsync(cancellationToken);

        if (overrides.Length == 0)
            dbContext.Add(FeatureOverride.Create(featureId: feature.Id, scope: FeatureScope.User, userId: request.UserId, isEnabled: enabled));

        foreach (FeatureOverride featureOverride in overrides.Where(featureOverride => featureOverride.IsEnabled != enabled))
            featureOverride.SetEnabled(enabled);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // An override was changed by another request since it was read: the version is the concurrency token.
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        await publisher.Publish(new InvalidateUserCacheEvent(request.UserId), cancellationToken);

        return new FeatureOverrideState
        {
            FeatureId = feature.Id,
            UserId = request.UserId,
            Enabled = enabled,
            UpdatedAt = overrides.Select(featureOverride => featureOverride.LastUpdatedOn ?? featureOverride.CreatedOn).DefaultIfEmpty(clock.UtcNow).Max(),
        };
    }
}
