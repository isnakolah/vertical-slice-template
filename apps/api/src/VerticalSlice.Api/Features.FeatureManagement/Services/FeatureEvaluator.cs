using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

internal sealed class FeatureEvaluator(
        IDateTimeService dateTimeService,
        IApplicationDbContext dbContext,
        IDistributedCache? distCache,
        IMemoryCache memCache,
        ILogger<FeatureEvaluator> logger
    ) : IFeatureEvaluator
{
    private const string VersionKey = "features:version";
    private static readonly TimeSpan TimeToLive = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long a server answers from the version it last read before reading the shared one again. A change made on
    /// this server applies at once; one made on another server applies here within this long.
    /// </summary>
    internal static readonly TimeSpan VersionHold = TimeSpan.FromSeconds(5);

    public async Task<bool> IsEnabledAsync(string featureName, OrganizationId? orgId, ApplicationUserId? userId, CancellationToken cancellationToken = default)
    {
        string version = await GetVersionAsync(cancellationToken);

        // The IDs themselves, not their ToString(): that's a Hashids encode each, on every gated request.
        AnswerKey cacheKey = new(version, featureName, orgId, userId);

        if (memCache.TryGetValue(cacheKey, out bool cached))
        {
            return cached;
        }

        (Feature feature, FeatureErrors.NotRegistered? lookupError) = await dbContext
            .GetQueryable<Feature>()
            .AsNoTracking()
            .FirstOrErrorAsync(
                predicate: registered => registered.Name == featureName,
                onMissing: () => new FeatureErrors.NotRegistered(featureName),
                cancellationToken: cancellationToken);

        // A feature that isn't registered is off, the same as one behind its kill switch.
        if (lookupError is FeatureErrors.NotRegistered)
            return CacheDisabled(cacheKey);

        if (feature.IsKillSwitch)
            return CacheDisabled(cacheKey);

        bool isFeatureEnabled = feature.IsEnabled;

        // Only the columns the answer needs: IX_FeatureOverride_Lookup holds them all, so no row is read.
        List<OverrideState> featureOverrides = await dbContext
            .GetQueryable<FeatureOverride>()
            .Where(o =>
                o.FeatureId == feature.Id
                && (o.Scope == FeatureScope.System
                    || (o.Scope == FeatureScope.Organization && o.OrganizationId == orgId)
                    || (o.Scope == FeatureScope.User && o.UserId == userId)))
            .Select(o => new OverrideState(o.Scope, o.IsEnabled, o.StartsOnUtc, o.EndsOnUtc))
            .ToListAsync(cancellationToken);

        Apply(featureOverrides.Where(featureOverride => featureOverride.Scope == FeatureScope.System),
            ref isFeatureEnabled);
        Apply(featureOverrides.Where(featureOverride => featureOverride.Scope == FeatureScope.Organization),
            ref isFeatureEnabled);
        Apply(featureOverrides.Where(featureOverride => featureOverride.Scope == FeatureScope.User),
            ref isFeatureEnabled);

        memCache.Set(cacheKey, isFeatureEnabled, TimeToLive);

        return isFeatureEnabled;
    }
    private void Apply(IEnumerable<OverrideState> featureOverrides, ref bool featureEnabled)
    {
        foreach (OverrideState featureOverride in featureOverrides)
        {
            if (featureOverride.StartsOnUtc is { } startDate && startDate > dateTimeService.UtcNow)
                continue;
            if (featureOverride.EndsOnUtc is { } endDate && endDate <= dateTimeService.UtcNow) 
                continue;
            if (featureOverride.IsEnabled.HasValue) 
                featureEnabled = featureOverride.IsEnabled.Value;
        }
    }
    /// <inheritdoc />
    public async Task InvalidateAsync(CancellationToken cancellationToken)
    {
        string version = Guid.NewGuid().ToString("N");

        // Fails open: the change still applies on this server, and on the others once the cache is back.
        if (distCache is not null
            && await distCache.SetStringOrErrorAsync(VersionKey, version, new DistributedCacheEntryOptions(), cancellationToken) is { } writeError)
            logger.LogWarning(writeError.Cause, "Feature change not shared: the cache is unavailable, so other servers keep their answers until it's back");

        // This server stops using its old answers now, without waiting for its hold on the old version to run out.
        Held().Replace(version, dateTimeService.UtcNow + VersionHold);
    }

    // Part of every answer's key. Read from the cache all servers share, so a change on one clears the answers of all,
    // but only once per VersionHold: reading it on every gated request costs a round trip each.
    private async Task<string> GetVersionAsync(CancellationToken cancellationToken)
    {
        HeldVersion held = Held();
        (string current, DateTime until, long generation) = held.Read();

        if (until > dateTimeService.UtcNow || distCache is null)
            return current;

        (string read, Errors<CacheErrors.Miss, CacheErrors.Unavailable>? error) = await distCache.GetStringOrErrorAsync(VersionKey, cancellationToken);

        if (error != null)
            return error switch
            {
                // Never invalidated since the cache started: the first version.
                CacheErrors.Miss => held.ReplaceIfUnchanged(generation, "0", dateTimeService.UtcNow + VersionHold),
                // Fails open: keep this server's answers for another hold rather than fail gated requests.
                CacheErrors.Unavailable unavailable => KeepCurrent(held, generation, current, unavailable),
            };

        return held.ReplaceIfUnchanged(generation, read, dateTimeService.UtcNow + VersionHold);
    }

    private string KeepCurrent(HeldVersion held, long generation, string current, CacheErrors.Unavailable unavailable)
    {
        logger.LogWarning(unavailable.Cause, "Feature version not read: the cache is unavailable, so this server keeps its answers for {Hold}", VersionHold);

        return held.ReplaceIfUnchanged(generation, current, dateTimeService.UtcNow + VersionHold);
    }

    // One per server, in the memory cache every request's evaluator shares. Timed by the service's clock rather than the
    // cache's, so tests can move it on.
    private HeldVersion Held()
    {
        if (memCache.TryGetValue(VersionKey, out HeldVersion? held))
            return held!;

        // Once per server: two first requests mustn't each make one, or an invalidation could land on the one replaced.
        lock (CreateLock)
            return memCache.GetOrCreate(VersionKey, entry =>
            {
                entry.Priority = CacheItemPriority.NeverRemove;
                return new HeldVersion();
            })!;
    }

    private static readonly Lock CreateLock = new();

    /// <summary>The version this server answers from, and until when, before it reads the shared one again.</summary>
    private sealed class HeldVersion
    {
        private readonly Lock _lock = new();
        private string _version = "0";
        private DateTime _until = DateTime.MinValue;
        private long _generation;

        public (string Version, DateTime Until, long Generation) Read()
        {
            lock (_lock)
                return (_version, _until, _generation);
        }

        public void Replace(string version, DateTime until)
        {
            lock (_lock)
                (_version, _until, _generation) = (version, until, _generation + 1);
        }

        // A read of the shared version that started before an invalidation on this server finishes after it: the
        // invalidation's version is the newer one, so it stays.
        public string ReplaceIfUnchanged(long generation, string version, DateTime until)
        {
            lock (_lock)
            {
                if (_generation == generation)
                    (_version, _until, _generation) = (version, until, _generation + 1);

                return _version;
            }
        }
    }

    private sealed record OverrideState(FeatureScope Scope, bool? IsEnabled, DateTime? StartsOnUtc, DateTime? EndsOnUtc);

    private readonly record struct AnswerKey(string Version, string FeatureName, OrganizationId? OrganizationId, ApplicationUserId? UserId);

    private bool CacheDisabled(AnswerKey cacheKey)
    {
        memCache.Set(cacheKey, false, TimeToLive);

        return false;
    }
}
