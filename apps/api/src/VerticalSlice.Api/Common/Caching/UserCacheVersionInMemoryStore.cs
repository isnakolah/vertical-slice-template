using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.Extensions.Caching.Memory;
using System.Collections.Concurrent;
using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api;

/// <summary>Keeps cache versions in this server's memory.</summary>
/// <param name="memoryCache">The cache that holds the versions.</param>
/// <remarks>Other servers aren't told of a change: they keep what they cached until it expires.</remarks>
public sealed class UserCacheVersionInMemoryStore(
        IMemoryCache memoryCache
    ) : ICacheVersionStore
{
    private sealed class VersionCounter { public long Value; }

    private static readonly ConcurrentDictionary<string, object> Locks = new();

    private static string BuildUserCacheVersionKey(ApplicationUserId userId) => $"u:{userId}";
    private static string BuildOrgCacheVersionKey(OrganizationId orgId) => $"o:{orgId}";

    private const string SystemCacheVersionKey = "sys";

    private VersionCounter EnsureCounter(string key)
    {
        if (memoryCache.TryGetValue(key, out VersionCounter? counter) && counter is not null)
            return counter;

        object gate = Locks.GetOrAdd(key, _ => new object());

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
        VersionCounter counter = EnsureCounter(key);
        Interlocked.Increment(ref counter.Value);
    }

    /// <inheritdoc/>
    public string GetCurrentVersion(ApplicationUserId userId, OrganizationId organizationId, string key = "")
    {
        long sysVer = EnsureCounter(SystemCacheVersionKey).Value;
        long orgVer = EnsureCounter(BuildOrgCacheVersionKey(organizationId)).Value;
        long userVer = EnsureCounter(BuildUserCacheVersionKey(userId)).Value;

        return $"{key}:sys:{sysVer}.org:{organizationId}:{orgVer}.user:{userId}:{userVer}";
    }

    /// <inheritdoc/>
    public void IncrementUserVersion(ApplicationUserId userId)
    {
        IncrementCounter(BuildUserCacheVersionKey(userId));
    }

    /// <inheritdoc/>
    public void IncrementSystemVersion()
    {
        IncrementCounter(SystemCacheVersionKey);
    }

    /// <inheritdoc/>
    public void IncrementOrganizationVersion(OrganizationId organizationId)
    {
        IncrementCounter(BuildOrgCacheVersionKey(organizationId));
    }
}