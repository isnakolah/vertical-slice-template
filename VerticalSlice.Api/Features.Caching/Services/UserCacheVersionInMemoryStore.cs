using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.Extensions.Caching.Memory;
using System.Collections.Concurrent;
using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

public sealed class UserCacheVersionInMemoryStore(
        IMemoryCache memoryCache
    ) : ICacheVersionStore
{
    private sealed class VersionCounter { public long Value; }

    private static readonly ConcurrentDictionary<string, object> _locks = new();

    private static string BuildUserCacheVersionKey(ApplicationUserID userId) => $"u:{userId}";
    private static string BuildOrgCacheVersionKey(OrganizationID orgId) => $"o:{orgId}";

    private const string SystemCacheVersionKey = "sys";

    private VersionCounter EnsureCounter(string key)
    {
        if (memoryCache.TryGetValue(key, out VersionCounter? counter) && counter is not null)
            return counter;

        var gate = _locks.GetOrAdd(key, _ => new object());

        lock (gate)
        {
            if (memoryCache.TryGetValue(key, out counter) && counter is not null)
                return counter;

            counter = new VersionCounter { Value = 1 };

            memoryCache.Set(key, counter, new MemoryCacheEntryOptions
            {
                Priority = CacheItemPriority.High
            });
    
            return counter;
        }
    }
    
    private void IncrementCounter(string key)
    {
        var counter = EnsureCounter(key);
        Interlocked.Increment(ref counter.Value);
    }

    public string GetCurrentVersion(ApplicationUserID userId, OrganizationID organizationId, string key = "")
    {
        var sysVer = EnsureCounter(SystemCacheVersionKey).Value;
        var orgVer = EnsureCounter(BuildOrgCacheVersionKey(organizationId)).Value;
        var userVer = EnsureCounter(BuildUserCacheVersionKey(userId)).Value;

        return $"{key}:sys:{sysVer}.org:{organizationId}:{orgVer}.user:{userId}:{userVer}";
    }

    public void IncrementUserVersion(ApplicationUserID userId)
    {
        IncrementCounter(BuildUserCacheVersionKey(userId));
    }

    public void IncrementSystemVersion()
    {
        IncrementCounter(SystemCacheVersionKey);
    }

    public void IncrementOrganizationVersion(OrganizationID organizationID)
    {
        IncrementCounter(BuildOrgCacheVersionKey(organizationID));
    }
}