using Microsoft.Extensions.Caching.Distributed;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>A cache whose store is down: every call throws what a Redis client throws on a timeout, or <paramref name="failure"/>.</summary>
public sealed class FailingDistributedCache(Func<Exception>? failure = null) : IDistributedCache
{
    private readonly Func<Exception> _failure = failure ?? (() => new TimeoutException("The cache didn't answer."));

    public byte[]? Get(string key) => throw _failure();
    public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Task.FromException<byte[]?>(_failure());
    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw _failure();
    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => Task.FromException(_failure());
    public void Refresh(string key) => throw _failure();
    public Task RefreshAsync(string key, CancellationToken token = default) => Task.FromException(_failure());
    public void Remove(string key) => throw _failure();
    public Task RemoveAsync(string key, CancellationToken token = default) => Task.FromException(_failure());
}
