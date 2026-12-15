namespace VerticalSlice.Api;

/// <summary>Raises the organization's cache version when an <see cref="InvalidateOrganizationCacheEvent"/> is published.</summary>
/// <param name="versionStore">Where the versions are kept.</param>
public sealed class InvalidateOrganizationCacheEventHandler(
        ICacheVersionStore versionStore
    ) : INotificationHandler<InvalidateOrganizationCacheEvent>
{
    /// <inheritdoc/>
    public Task Handle(InvalidateOrganizationCacheEvent notification, CancellationToken cancellationToken)
    {
        versionStore.IncrementOrganizationVersion(notification.OrganizationId);

        return Task.CompletedTask;
    }
}