using VerticalSlice.Api.Features.FeatureManagement.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

using ToggleFeatureOutcome = Outcome<
    FeatureSettingsViewModel,
    FeatureErrors.NotFound,
    FeatureErrors.Deprecated,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Set a feature's global state</summary>
/// <remarks>
/// Turns the feature on or off with { "<see cref="FeatureStateDTO.Enabled"/>": bool } for everyone without an override of
/// their own: an organization's or a user's state still wins, and an active kill switch still keeps it off for everyone.
/// Neither the kill switch nor any override changes. Returns the feature's settings, as GET /api/v1/features lists them.
/// Only a system admin can use it; anyone else gets a <see cref="RequestErrors.Forbidden">403</see>. A deprecated feature
/// is a <see cref="FeatureErrors.Deprecated">409</see>, since no endpoint declares it. Setting the state it already has
/// succeeds and saves nothing, so the call is safe to retry. The change applies on this server from the next request, and
/// on every other at its next poll.
/// </remarks>
[Authorize]
[UpdateCommand(Routes.Features.State)]
public sealed record ToggleFeatureCommand(
        [FromRoute] FeatureId FeatureId,
        [FromBody] FeatureStateDTO State
    ) : ISystemAdminRequest, IControlPlaneRequest, IHasRequestPromises<ToggleFeatureCommand>
{
    public static void Promises(RequestPromises<ToggleFeatureCommand> it) => it
        .IsAbout<Feature>()
            .SeenBy(Audience.SignedIn)
            .OthersGet<FeatureErrors.NotFound>()
        .IsSentBy(Audience.SystemAdmins)
        .Refuses<FeatureErrors.Deprecated>(when: (feature, saved) => feature.IsDeprecated)
        .Does((feature, request, caller) => feature.SetEnabled(request.State.Enabled!.Value))
            .AlsoChanges<FeatureConfigurationVersion>(because: "every server reloads its features once it moves on")
            .SentAgain().ChangesNothing();
}

public sealed class ToggleFeatureCommandHandler(
        IApplicationDbContext dbContext,
        IFeatureSnapshotLoader flags,
        IEventPublisher publisher
    ) : IRequestHandler<ToggleFeatureCommand, ToggleFeatureOutcome>
{
    public async Task<ToggleFeatureOutcome> HandleAsync(ToggleFeatureCommand request, CancellationToken cancellationToken)
    {
        bool enabled = request.State.Enabled.GetValueOrDefault();

        // Its overrides too: the answer counts them.
        (Feature feature, FeatureErrors.NotFound? error) = await dbContext
            .GetQueryable<Feature>()
            .Include(existing => existing.FeatureOverrides)
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.FeatureId,
                onMissing: () => new FeatureErrors.NotFound(request.FeatureId),
                cancellationToken: cancellationToken);

        if (error is FeatureErrors.NotFound)
            return error;

        if (feature.IsDeprecated)
            return new FeatureErrors.Deprecated(feature.Id, feature.Name);

        // The target state already holds: nothing to save.
        if (feature.IsEnabled == enabled)
            return feature.ToFeatureSettingsViewModel();

        feature.SetEnabled(enabled);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<ToggleFeatureOutcome>();

        await flags.ReloadAsync(cancellationToken);

        await publisher.Publish(new InvalidateSystemWideCacheEvent(), cancellationToken);

        return feature.ToFeatureSettingsViewModel();
    }
}
