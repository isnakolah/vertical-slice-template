namespace VerticalSlice.Api.Features.FeatureManagement.Services;

/// <summary>The flag configuration this server decides from. Reading it does no I/O.</summary>
public interface IFeatureSnapshot
{
    /// <summary>Gets the latest snapshot, or <see cref="FeatureSnapshot.NotLoaded"/> before the first load succeeds.</summary>
    FeatureSnapshot Current { get; }
}

/// <summary>Reloads the flag configuration now, rather than at the next poll.</summary>
public interface IFeatureSnapshotLoader
{
    /// <summary>Reloads the snapshot, so a change this server just saved applies from its next request.</summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <remarks>A failure is logged and the previous snapshot kept, until the next poll.</remarks>
    Task ReloadAsync(CancellationToken cancellationToken);
}

/// <summary>Holds the current snapshot. Swapping the reference is atomic, so readers never see half a reload.</summary>
internal sealed class FeatureSnapshotStore : IFeatureSnapshot
{
    private volatile FeatureSnapshot _current = FeatureSnapshot.NotLoaded;

    public FeatureSnapshot Current => _current;

    public void Replace(FeatureSnapshot snapshot) => _current = snapshot;
}
