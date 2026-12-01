using System.Text.Json;
using VerticalSlice.Api.Common.Services;
using Microsoft.Extensions.Caching.Distributed;

namespace VerticalSlice.Api;

/// <summary>Read-through cache for requests that have an <see cref="ICacheKeyBuilder{TRequest}"/>.</summary>
[AppliesWhenImplemented(typeof(ICacheKeyBuilder<>))]
public sealed class CachingStep<TRequest, TResponse>(
        ICacheKeyBuilder<TRequest> keyBuilder,
        IDistributedCache distributedCache
    ) : IPipelineStep<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> HandleAsync(TRequest request, Func<CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken)
    {
        var key = await keyBuilder.BuildAsync(request, cancellationToken);

        if (string.IsNullOrWhiteSpace(key))
            return await next(cancellationToken);

        if (await distributedCache.GetStringAsync(key, cancellationToken) is { } hit)
            return JsonSerializer.Deserialize<TResponse>(hit)!;

        var response = await next(cancellationToken);

        var options = new DistributedCacheEntryOptions().SetAbsoluteExpiration(keyBuilder.Ttl);

        await distributedCache.SetStringAsync(key, JsonSerializer.Serialize(response), options, cancellationToken);

        return response;
    }
}
