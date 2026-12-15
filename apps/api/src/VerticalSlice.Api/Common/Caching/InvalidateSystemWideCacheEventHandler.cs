using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api;

/// <summary>Raises the system's cache version when an <see cref="InvalidateSystemWideCacheEvent"/> is published.</summary>
/// <param name="versionStore">Where the versions are kept.</param>
public sealed class InvalidateSystemWideCacheEventHandler(
        ICacheVersionStore versionStore
    ) : INotificationHandler<InvalidateSystemWideCacheEvent>
{
    /// <inheritdoc/>
    public Task Handle(InvalidateSystemWideCacheEvent notification, CancellationToken cancellationToken)
    {
        versionStore.IncrementSystemVersion();

        return Task.CompletedTask;
    }
}
