using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api;

/// <summary>Raises the user's cache version when an <see cref="InvalidateUserCacheEvent"/> is published.</summary>
/// <param name="versionStore">Where the versions are kept.</param>
public sealed class InvalidateUserCacheEventHandler(
        ICacheVersionStore versionStore
    ) : INotificationHandler<InvalidateUserCacheEvent>
{
    /// <inheritdoc/>
    public Task Handle(InvalidateUserCacheEvent notification, CancellationToken cancellationToken)
    {
        versionStore.IncrementUserVersion(notification.UserId);

        return Task.CompletedTask;
    }
}