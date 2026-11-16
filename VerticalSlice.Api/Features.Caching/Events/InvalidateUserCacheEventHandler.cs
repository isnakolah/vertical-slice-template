using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api.Features.Caching.Events;

public sealed class InvalidateUserCacheEventHandler(
        ICacheVersionStore versionStore
    ) : INotificationHandler<InvalidateUserCacheEvent>
{
    public Task Handle(InvalidateUserCacheEvent notification, CancellationToken cancellationToken)
    {
        versionStore.IncrementUserVersion(notification.UserID);

        return Task.CompletedTask;
    }
}