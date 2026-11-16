using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api.Features.Caching.Events;

public sealed class InvalidateOrganizationCacheEventHandler(
        ICacheVersionStore versionStore
    ) : INotificationHandler<InvalidateOrganizationCacheEvent>
{
    public Task Handle(InvalidateOrganizationCacheEvent notification, CancellationToken cancellationToken)
    {
        versionStore.IncrementOrganizationVersion(notification.OrganizationID);

        return Task.CompletedTask;
    }
}