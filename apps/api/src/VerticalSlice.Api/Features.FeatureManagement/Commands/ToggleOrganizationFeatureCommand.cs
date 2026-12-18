using VerticalSlice.Api.Features.FeatureManagement.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
using VerticalSlice.Api.Features.Organizations;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

using ToggleOrganizationFeatureOutcome = Outcome<
    FeatureOverrideState,
    FeatureErrors.NotFound,
    OrganizationErrors.NotFound,
    RequestErrors.Forbidden,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Set a feature's state for an organization</summary>
/// <remarks>
/// Turns the feature on or off for one organization with { "<see cref="FeatureStateDTO.Enabled"/>": bool }, overriding the
/// global state for its members (a user's own override still wins), and returns the organization's state. Needs an admin of
/// the organization, or a system admin: another member gets a <see cref="RequestErrors.Forbidden">403</see>, and an
/// organization you're not a member of is a <see cref="OrganizationErrors.NotFound">404</see>. Setting the state it already
/// has succeeds, so the call is safe to retry.
/// </remarks>
[Authorize]
[UpdateCommand(Routes.Features.OrganizationState)]
public sealed record ToggleOrganizationFeatureCommand(
        [FromRoute] FeatureId FeatureId,
        [FromRoute] OrganizationId OrganizationId,
        [FromBody] FeatureStateDTO State
    ) : IControlPlaneRequest, IHasRequestPromises<ToggleOrganizationFeatureCommand>
{
    public static void Promises(RequestPromises<ToggleOrganizationFeatureCommand> it) => it
        .IsAbout<Organization>()
            .SeenBy(Audience.ItsMembers | Audience.SystemAdmins)
            .OthersGet<OrganizationErrors.NotFound>()
        .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
        .Leaves<FeatureOverride>(
            "of the feature for the organization, set to the state sent",
            which: (row, request) => row.FeatureId == request.FeatureId
                                     && row.Scope == FeatureScope.Organization
                                     && row.OrganizationId == request.OrganizationId,
            holds: (row, request) => row.IsEnabled == request.State.Enabled)
            .AlsoChanges<FeatureConfigurationVersion>(because: "every server reloads its features once it moves on");
}

public sealed class ToggleOrganizationFeatureCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access,
        IDateTimeService clock,
        IFeatureSnapshotLoader flags,
        IEventPublisher publisher
    ) : IRequestHandler<ToggleOrganizationFeatureCommand, ToggleOrganizationFeatureOutcome>
{
    public async Task<ToggleOrganizationFeatureOutcome> HandleAsync(
        ToggleOrganizationFeatureCommand request, CancellationToken cancellationToken)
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

        // An organization the caller isn't a member of: the same 404 as one that doesn't exist.
        IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

        bool organizationVisible = await visibleOrganizations
            .AnyAsync(organization => organization.Id == request.OrganizationId, cancellationToken);

        if (!organizationVisible)
            return new OrganizationErrors.NotFound(request.OrganizationId);

        RequestErrors.Forbidden? forbidden = await access.RequireAdminOfAsync(request.OrganizationId, cancellationToken);

        if (forbidden is RequestErrors.Forbidden)
            return forbidden;

        // Every organization-scoped override of the organization, whoever it was set up for, decides its state.
        FeatureOverride[] overrides = await dbContext
            .GetQueryable<FeatureOverride>()
            .Where(featureOverride =>
                featureOverride.FeatureId == feature.Id
                && featureOverride.Scope == FeatureScope.Organization
                && featureOverride.OrganizationId == request.OrganizationId)
            .ToArrayAsync(cancellationToken);

        if (overrides.Length == 0)
            dbContext.Add(FeatureOverride.Create(featureId: feature.Id, scope: FeatureScope.Organization, organizationId: request.OrganizationId, isEnabled: enabled));

        foreach (FeatureOverride featureOverride in overrides.Where(featureOverride => featureOverride.IsEnabled != enabled))
            featureOverride.SetEnabled(enabled);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        // Changed: an override was changed by another request since it was read; the version is the concurrency token.
        if (saveError is { } failed)
            return failed.PassOn<ToggleOrganizationFeatureOutcome>();

        // The save gave the version row a new token, so every server picks the change up at its next poll. Reloading
        // here applies it on this server from the next request.
        await flags.ReloadAsync(cancellationToken);
        await publisher.Publish(new InvalidateOrganizationCacheEvent(request.OrganizationId), cancellationToken);

        return new FeatureOverrideState
        {
            FeatureId = feature.Id,
            OrganizationId = request.OrganizationId,
            Enabled = enabled,
            UpdatedAt = overrides
                .Select(featureOverride => featureOverride.LastUpdatedOn ?? featureOverride.CreatedOn)
                .DefaultIfEmpty(clock.UtcNow)
                .Max(),
        };
    }
}
