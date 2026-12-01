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
        IMemoryCache memCache
    ) : IFeatureEvaluator
{
    private static readonly TimeSpan TimeToLive = TimeSpan.FromMinutes(2);

    public async Task<bool> IsEnabledAsync(string featureName, OrganizationId? orgId, ApplicationUserId? userId, CancellationToken cancellationToken = default)
    {
        int version = await GetVersionAsync(cancellationToken);

        string cacheKey = $"f:{version}:{featureName}:{orgId}:{userId}";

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

        List<FeatureOverride> featureOverrides = await dbContext
            .GetQueryable<FeatureOverride>()
            .AsNoTracking()
            .Where(o =>
                o.FeatureId == feature.Id
                && (o.Scope == FeatureScope.System
                    || (o.Scope == FeatureScope.Organization && o.OrganizationId == orgId)
                    || (o.Scope == FeatureScope.User && o.UserId == userId)))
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
    private void Apply(IEnumerable<FeatureOverride> featureOverrides, ref bool featureEnabled)
    {
        foreach (FeatureOverride featureOverride in featureOverrides)
        {
            if (featureOverride.StartsOnUtc is { } startDate && startDate > dateTimeService.UtcNow)
                continue;
            if (featureOverride.EndsOnUtc is { } endDate && endDate <= dateTimeService.UtcNow) 
                continue;
            if (featureOverride.IsEnabled.HasValue) 
                featureEnabled = featureOverride.IsEnabled.Value;
        }
    }
    private async Task<int> GetVersionAsync(CancellationToken ct)
    {
        if (distCache is null) 
            return 0;

        byte[]? b = await distCache.GetAsync("features:v", ct);

        // Anything shorter than an int isn't a version BumpAsync wrote; reading it would throw.
        return b is { Length: >= sizeof(int) }
            ? BitConverter.ToInt32(b, 0)
            : 0;
    }

    private bool CacheDisabled(string cacheKey)
    {
        memCache.Set(cacheKey, false, TimeToLive);

        return false;
    }
}
