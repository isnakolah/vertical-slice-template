using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api;

public sealed class InvalidateOrganizationCacheEventHandler(
        ICacheVersionStore versionStore
    ) : INotificationHandler<InvalidateOrganizationCacheEvent>
{
    public Task Handle(InvalidateOrganizationCacheEvent notification, CancellationToken cancellationToken)
    {
        versionStore.IncrementOrganizationVersion(notification.OrganizationId);

        return Task.CompletedTask;
    }
}