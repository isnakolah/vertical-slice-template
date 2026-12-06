using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api;

public sealed class InvalidateUserCacheEventHandler(
        ICacheVersionStore versionStore
    ) : INotificationHandler<InvalidateUserCacheEvent>
{
    public Task Handle(InvalidateUserCacheEvent notification, CancellationToken cancellationToken)
    {
        versionStore.IncrementUserVersion(notification.UserId);

        return Task.CompletedTask;
    }
}