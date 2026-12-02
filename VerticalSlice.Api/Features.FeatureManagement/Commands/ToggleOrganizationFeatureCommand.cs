using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.FeatureManagement.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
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
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[UpdateCommand(
    route: Routes.Features.OrganizationState,
    summary: "Set a feature's state for an organization",
    description: "Turns the feature on or off for one organization with { \"enabled\": bool }, overriding the global state for its members (a user's own override still wins), and returns the organization's state. An organization you're not a member of is a 404. Setting the state it already has succeeds, so the call is safe to retry."
)]
public sealed record ToggleOrganizationFeatureCommand(
        [FromRoute] FeatureId FeatureId,
        [FromRoute] OrganizationId OrganizationId,
        [FromBody] FeatureStateDTO State
    );

public sealed class ToggleOrganizationFeatureCommandHandler(
        IApplicationDbContext dbContext,
        IDateTimeService clock,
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

        // The tenant filter hides organizations the caller isn't a member of: the same 404 as one that doesn't exist.
        bool organizationVisible = await dbContext
            .GetQueryable<Organization>()
            .AnyAsync(organization => organization.Id == request.OrganizationId, cancellationToken);

        if (!organizationVisible)
            return new OrganizationErrors.NotFound(request.OrganizationId);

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

        if (saveError is not null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // An override was changed by another request since it was read: the version is the concurrency token.
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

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
