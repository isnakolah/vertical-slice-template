using System.Text.Json;
using System.Reflection;
using VerticalSlice.Api.Common.Services;
using Microsoft.Extensions.Caching.Distributed;

namespace VerticalSlice.Api;

public sealed class CachingBehavior<TRequest, TResponse>(
        IServiceProvider serviceProvider,
        IDistributedCache distributedCache
    ) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        // 1) Resolve the keyed provider from CachedAttribute if present
        var requestType = typeof(TRequest);
        var cachedAttr = requestType.GetCustomAttribute<CachedAttribute>();
        var keyName = cachedAttr?.KeyBuilderType.FullName ?? requestType.FullName!;

        var provider = serviceProvider.GetKeyedService<ICacheKeyBuilder<TRequest>>(keyName);

        if (provider is null)
            return await next(cancellationToken); // No provider registered → skip caching

        // 2) Build cache key (async)
        var key = await provider.BuildAsync(request, cancellationToken);
        if (string.IsNullOrWhiteSpace(key))
            return await next(cancellationToken);

        // 3) Read-through
        if (await distributedCache.GetStringAsync(key, cancellationToken) is { } hit)
            return JsonSerializer.Deserialize<TResponse>(hit)!;

        // 4) Miss → execute handler
        var response = await next(cancellationToken);

        // 5) Write with TTL
        var opts = new DistributedCacheEntryOptions().SetAbsoluteExpiration(provider.Ttl);

        var payload = JsonSerializer.Serialize(response);

        await distributedCache.SetStringAsync(key, payload, opts, cancellationToken);

        return response;
    }
}