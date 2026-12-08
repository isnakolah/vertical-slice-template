using Microsoft.Extensions.Options;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

/// <summary>
/// Loads the flag snapshot at startup, then reads the version row every <see cref="FeatureFlagsOptions.PollInterval"/>
/// and reloads only when it changed. A failed read keeps the snapshot this server has: an old configuration serves better
/// than none, and the next poll tries again.
/// </summary>
internal sealed class FeatureSnapshotLoader(
        IServiceScopeFactory scopeFactory,
        FeatureSnapshotStore store,
        IOptions<FeatureFlagsOptions> options,
        ILogger<FeatureSnapshotLoader> logger
    ) : BackgroundService, IFeatureSnapshotLoader
{
    // One load at a time, so a slow load that started first can't replace the snapshot a later one built.
    private readonly SemaphoreSlim _loading = new(1, 1);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        // Bounded, so a database that doesn't answer can't stop the server starting. Until a load succeeds, every flag
        // answers with its declared default and /health/ready answers 503.
        using CancellationTokenSource startup = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        startup.CancelAfter(options.Value.StartupTimeout);

        await RefreshSafelyAsync(force: true, startup.Token);

        if (!store.Current.IsLoaded)
            logger.LogWarning("Feature flags weren't loaded within {StartupTimeout}; serving with declared defaults until they are", options.Value.StartupTimeout);

        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Cancelled at shutdown: the loop then ends rather than throwing.
            await Task.Delay(NextPoll(), stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            if (stoppingToken.IsCancellationRequested)
                return;

            // Never forced: the poll reads the version alone, and reloads only when it differs. A server that hasn't
            // loaded yet loads in full.
            await RefreshSafelyAsync(force: false, stoppingToken);
        }
    }

    /// <inheritdoc />
    public Task ReloadAsync(CancellationToken cancellationToken) => RefreshSafelyAsync(force: true, cancellationToken);

    private TimeSpan NextPoll()
    {
        FeatureFlagsOptions settings = options.Value;
        double jitter = settings.PollJitter.TotalMilliseconds * Random.Shared.NextDouble();

        return settings.PollInterval + TimeSpan.FromMilliseconds(jitter);
    }

    // A fault no adapter names mustn't end the poll, which would stop the host, nor fail a toggle that has already saved:
    // it's logged, and the snapshot kept.
    private async Task RefreshSafelyAsync(bool force, CancellationToken cancellationToken)
    {
        Task refresh = RefreshAsync(force, cancellationToken);

        await refresh.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        if (refresh.IsFaulted)
            logger.LogError(refresh.Exception, "Feature flags couldn't be reloaded; keeping the snapshot from version {Version}", store.Current.Version);
    }

    private async Task RefreshAsync(bool force, CancellationToken cancellationToken)
    {
        await _loading.WaitAsync(cancellationToken);

        try
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            IFeatureConfigurationSource source = scope.ServiceProvider.GetRequiredService<IFeatureConfigurationSource>();
            FeatureSnapshot current = store.Current;

            if (!force && current.IsLoaded)
            {
                (Guid version, FeatureErrors.ConfigurationUnavailable? versionError) = await source.ReadVersionAsync(cancellationToken);

                if (versionError is FeatureErrors.ConfigurationUnavailable)
                {
                    LogUnavailable(versionError, current);
                    return;
                }

                if (version == current.Version)
                    return;
            }

            (FeatureSnapshot snapshot, FeatureErrors.ConfigurationUnavailable? loadError) = await source.ReadSnapshotAsync(cancellationToken);

            if (loadError is FeatureErrors.ConfigurationUnavailable)
            {
                LogUnavailable(loadError, current);
                return;
            }

            store.Replace(snapshot);
        }
        finally
        {
            _loading.Release();
        }
    }

    private void LogUnavailable(FeatureErrors.ConfigurationUnavailable error, FeatureSnapshot current) =>
        logger.LogWarning(
            error.Cause,
            "Feature flags couldn't be read ({ErrorCode}); keeping the snapshot from version {Version}, loaded: {IsLoaded}",
            error.Code,
            current.Version,
            current.IsLoaded);

    public override void Dispose()
    {
        _loading.Dispose();
        base.Dispose();
    }
}
