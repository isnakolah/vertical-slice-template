using System.Diagnostics.CodeAnalysis;
using System.Reflection;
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
        string key = await keyBuilder.BuildAsync(request, cancellationToken);

        if (string.IsNullOrWhiteSpace(key))
            return await next(cancellationToken);

        if (await distributedCache.GetStringAsync(key, cancellationToken) is { } hit)
            return CachedResponse<TResponse>.Read(hit);

        TResponse response = await next(cancellationToken);

        if (!CachedResponse<TResponse>.TryWrite(response, out string? json))
            return response;

        DistributedCacheEntryOptions options = new DistributedCacheEntryOptions().SetAbsoluteExpiration(keyBuilder.Ttl);

        await distributedCache.SetStringAsync(key, json, options, cancellationToken);

        return response;
    }
}

/// <summary>
/// How a response is kept in the cache. An <see cref="IOutcome{T}"/> is kept by its success value alone: an error isn't
/// worth keeping, and System.Text.Json can't tell an outcome's cases apart to read one back.
/// </summary>
internal static class CachedResponse<TResponse>
{
    private static readonly Type? SuccessType = typeof(TResponse).GetInterfaces()
        .FirstOrDefault(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IOutcome<>))
        ?.GetGenericArguments()[0];

    // The outcome's constructor that takes its success value: Outcome<T, ...>(T value).
    private static readonly ConstructorInfo? FromSuccess = SuccessType is null ? null : typeof(TResponse).GetConstructor([SuccessType]);

    public static bool TryWrite(TResponse response, [NotNullWhen(true)] out string? json)
    {
        if (SuccessType is null)
        {
            json = JsonSerializer.Serialize(response);
            return true;
        }

        if (((IOutcome)response!).Value is not { } value || value is Error)
        {
            json = null;
            return false;
        }

        json = JsonSerializer.Serialize(value, SuccessType);
        return true;
    }

    public static TResponse Read(string json) =>
        FromSuccess is null
            ? JsonSerializer.Deserialize<TResponse>(json)!
            : (TResponse)FromSuccess.Invoke([JsonSerializer.Deserialize(json, SuccessType!)]);
}
