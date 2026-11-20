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
        var version = await GetVersionAsync(cancellationToken);

        var cacheKey = $"f:{version}:{featureName}:{orgId}:{userId}";

        if (memCache.TryGetValue(cacheKey, out bool cached))
        {
            return cached;
        }
    
        var feature = await dbContext
            .GetQueryable<Feature>()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                predicate: feature => feature.Name == featureName,
                cancellationToken: cancellationToken);

        if (feature is null || feature.IsKillSwitch)
        {
            memCache.Set(cacheKey, false, TimeToLive);

            return false;
        }

        var isFeatureEnabled = feature.IsEnabled;

        var featureOverrides = await dbContext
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
        foreach (var featureOverride in featureOverrides)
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

        var b = await distCache.GetAsync("features:v", ct);

        return b is null 
            ? 0 
            : BitConverter.ToInt32(b, 0);
    }
}