using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Events;

public sealed class SetupOrganizationAdminFeatureOverridesEventHandler (
        IApplicationDbContext dbContext,
        IDateTimeService dateTimeService
    ) : INotificationHandler<SetupOrganizationAdminFeatureOverridesEvent>
{
    public async Task Handle(SetupOrganizationAdminFeatureOverridesEvent notification, CancellationToken cancellationToken)
    {
        var featureIDs = await dbContext
            .GetQueryable<Feature>()
            .Where(feature =>
                !feature.IsDeprecated
                && feature.IsEnabled)
            .Select(feature => feature.Id)
            .ToArrayAsync(cancellationToken);

        var organizationFeatureOverriders = featureIDs
            .Distinct()
            .Select(featureId => FeatureOverride.Create(
                featureId: featureId,
                scope: FeatureScope.Organization,
                organizationId: notification.Organization.Id,
                userId: notification.User.Id,
                isEnabled: true,
                startsOnUtc: dateTimeService.UtcNow)
            )
            .ToArray();

        dbContext.AddRange(organizationFeatureOverriders);

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}