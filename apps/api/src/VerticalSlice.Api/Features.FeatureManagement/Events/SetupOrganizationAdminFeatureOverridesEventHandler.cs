using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Events;

/// <summary>Gives a new organization's admin an override for every enabled feature.</summary>
public sealed class SetupOrganizationAdminFeatureOverridesEventHandler(
        ILogger<SetupOrganizationAdminFeatureOverridesEventHandler> logger,
        IApplicationDbContext dbContext,
        IDateTimeService dateTimeService
    ) : INotificationHandler<SetupOrganizationAdminFeatureOverridesEvent>
{
    public async Task Handle(SetupOrganizationAdminFeatureOverridesEvent notification, CancellationToken cancellationToken)
    {
        FeatureId[] featureIds = await dbContext
            .GetQueryable<Feature>()
            .Where(feature =>
                !feature.IsDeprecated
                && feature.IsEnabled)
            .Select(feature => feature.Id)
            .ToArrayAsync(cancellationToken);

        FeatureOverride[] organizationFeatureOverrides = featureIds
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

        dbContext.AddRange(organizationFeatureOverrides);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        // Nobody is waiting on this, so a failure is logged for someone to set the overrides up by hand.
        if (saveError != null)
        {
            Error error = saveError switch
            {
                // The event was handled before: the admin has these overrides already.
                PersistenceErrors.Duplicate duplicate => duplicate,
                // The organization or its admin was deleted before this ran.
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

            logger.LogError(
                (error as PersistenceErrors.SaveFailed)?.Cause,
                "Feature overrides for admin {UserId} of organization {OrganizationId} weren't saved: {ErrorCode}",
                notification.User.Id.ToString(),
                notification.Organization.Id.ToString(),
                error.Code);

            return;
        }

        logger.LogInformation(
            "Set up {OverrideCount} feature overrides for admin {UserId} of organization {OrganizationId}",
            organizationFeatureOverrides.Length,
            notification.User.Id.ToString(),
            notification.Organization.Id.ToString());
    }
}
