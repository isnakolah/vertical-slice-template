using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Features.ToggleOrganization,
    summary: "Toggles a feature for a specific organization.",
    description: "Sets the organization's override state for the feature to enabled or disabled. Does not affect user-level overrides or the system default."
)]
public sealed record ToggleOrganizationFeatureCommand(
        [FromRoute] FeatureId FeatureId,
        [FromRoute] OrganizationId  OrganizationId,
        [FromQuery] bool TargetState
    ) : IHttpRequest;
    
public sealed class ToggleOrganizationFeatureCommandHandler(
        IApplicationDbContext dbContext,
        IDateTimeService dateTimeService,
        ICurrentUserService currentUserService,
        IEventPublisher publisher
    ) : IHttpRequestHandler<ToggleOrganizationFeatureCommand>
{
    public async Task<IResult> HandleAsync(ToggleOrganizationFeatureCommand request, CancellationToken cancellationToken)
    {
        var feature = await dbContext
            .GetQueryable<Feature>()
            .FirstOrDefaultAsync(
                feature => feature.Id == request.FeatureId, 
                cancellationToken);

        if (feature is null)
        {
            throw new EntityNotFoundException(typeof(Feature), request.FeatureId);
        }

        if (feature.IsEnabled == request.TargetState)
        {
            return Results.Ok($"No change: feature already {(feature.IsEnabled ? "enabled" : "disabled")}.");
        }

        await dbContext
            .GetQueryable<FeatureOverride>()
            .Where(featOverride => 
                featOverride.FeatureId == request.FeatureId 
                && featOverride.OrganizationId == request.OrganizationId
                && featOverride.IsEnabled != request.TargetState)
            .ExecuteUpdateAsync(
                propertyCalls => propertyCalls
                    .SetProperty(featureOverride => featureOverride.IsEnabled, _ => request.TargetState)
                    .SetProperty(featureOverride => featureOverride.LastUpdatedOn, _ => dateTimeService.UtcNow)
                    .SetProperty(featureOverride => featureOverride.LastUpdatedById, _ => currentUserService.UserId),
                cancellationToken);

        await publisher.Publish(new InvalidateOrganizationCacheEvent(request.OrganizationId), cancellationToken);

        return Results.Ok($"Feature has been {(request.TargetState ? "enabled" : "disabled")} for organization");
    }
}