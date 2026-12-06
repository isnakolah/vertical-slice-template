using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using VerticalSlice.Api.Common.Services;
using Microsoft.Extensions.Caching.Distributed;

namespace VerticalSlice.Api;

/// <summary>Read-through cache for requests that have an <see cref="ICacheKeyBuilder{TRequest}"/>.</summary>
[AppliesWhenImplemented(typeof(ICacheKeyBuilder<>))]
public sealed class CachingStep<TRequest, TResponse>(
        ICacheKeyBuilder<TRequest> keyBuilder,
        IDistributedCache distributedCache,
        ILogger<CachingStep<TRequest, TResponse>> logger
    ) : IPipelineStep<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IOutcomeFactory<TResponse>
{
    public async Task<TResponse> HandleAsync(TRequest request, Func<CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken)
    {
        string key = await keyBuilder.BuildAsync(request, cancellationToken);

        if (string.IsNullOrWhiteSpace(key))
            return await next(cancellationToken);

        if (await distributedCache.GetStringAsync(key, cancellationToken) is { } hit
            && CachedResponse<TResponse>.TryRead(hit, logger, out TResponse cached))
            return cached;

        TResponse response = await next(cancellationToken);

        if (!CachedResponse<TResponse>.TryWrite(response, out string? json))
            return response;

        DistributedCacheEntryOptions options = new DistributedCacheEntryOptions().SetAbsoluteExpiration(keyBuilder.Ttl);

        await distributedCache.SetStringAsync(key, json, options, cancellationToken);

        return response;
    }
}

/// <summary>
/// How an outcome is kept in the cache: by its success value alone. An error isn't worth keeping, and System.Text.Json
/// can't tell an outcome's cases apart to read one back. The outcome's own <see cref="IOutcomeFactory{TSelf}"/> names
/// the success type and rebuilds the outcome, so nothing here is found by reflection.
/// </summary>
internal static class CachedResponse<TResponse>
    where TResponse : IOutcomeFactory<TResponse>
{
    public static bool TryWrite(TResponse response, [NotNullWhen(true)] out string? json)
    {
        if (response.Value is not { } value || value is Error)
        {
            json = null;
            return false;
        }

        json = JsonSerializer.Serialize(value, TResponse.SuccessType);
        return true;
    }

    /// <summary>
    /// The cached outcome, or false for an entry that can't be used: <c>null</c>, or written before the success type
    /// changed shape. Either is a miss, so the handler runs and its response overwrites the entry.
    /// </summary>
    [ErrorAdapter]
    public static bool TryRead(string json, ILogger logger, out TResponse response)
    {
        try
        {
            if (JsonSerializer.Deserialize(json, TResponse.SuccessType) is { } value)
            {
                response = TResponse.FromSuccess(value);
                return true;
            }
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Cached {SuccessType} is unreadable; refreshing it", TResponse.SuccessType.Name);
        }

        response = default!;
        return false;
    }
}
