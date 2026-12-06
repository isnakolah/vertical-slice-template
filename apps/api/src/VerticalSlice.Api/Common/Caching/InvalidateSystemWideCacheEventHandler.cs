using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api;

public sealed class InvalidateSystemWideCacheEventHandler(
        ICacheVersionStore versionStore
    ) : INotificationHandler<InvalidateSystemWideCacheEvent>
{
    public Task Handle(InvalidateSystemWideCacheEvent notification, CancellationToken cancellationToken)
    {
        versionStore.IncrementSystemVersion();

        return Task.CompletedTask;
    }
}
