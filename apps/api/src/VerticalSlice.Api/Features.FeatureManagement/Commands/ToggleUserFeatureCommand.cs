using VerticalSlice.Api.Features.FeatureManagement.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.Services;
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
    RequestErrors.Forbidden,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[UpdateCommand(
    route: Routes.Features.UserState,
    summary: "Set a feature's state for a user",
    description: "Turns the feature on or off for one user with { \"enabled\": bool }, overriding the global and organization state for them, and returns the user's state. Needs an admin of an organization they belong to, or a system admin: a user you can see but don't manage is a 403, anyone else a 404. Setting the state the user already has succeeds, so the call is safe to retry."
)]
public sealed record ToggleUserFeatureCommand(
        [FromRoute] FeatureId FeatureId,
        [FromRoute] ApplicationUserId UserId,
        [FromBody] FeatureStateDTO State
    ) : IControlPlaneRequest;

public sealed class ToggleUserFeatureCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access,
        IDateTimeService clock,
        IFeatureSnapshotLoader flags,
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

        IQueryable<ApplicationUser> visibleUsers = await access.VisibleUsersAsync(cancellationToken);

        bool userVisible = await visibleUsers
            .AnyAsync(user => user.Id == request.UserId, cancellationToken);

        if (!userVisible)
            return new UserErrors.NotFound(request.UserId);

        // Not even for yourself: a member could otherwise switch on what their organization has off.
        RequestErrors.Forbidden? forbidden = await access.RequireAdminOfAsync(request.UserId, cancellationToken);

        if (forbidden is RequestErrors.Forbidden)
            return forbidden;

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

        // The save gave the version row a new token, so every server picks the change up at its next poll. Reloading
        // here applies it on this server from the next request.
        await flags.ReloadAsync(cancellationToken);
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
