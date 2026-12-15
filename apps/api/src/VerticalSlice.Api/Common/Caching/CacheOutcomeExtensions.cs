using System.Data.Common;
using System.Net.Sockets;
using Microsoft.Extensions.Caching.Distributed;

namespace VerticalSlice.Api;

/// <summary>
/// <see cref="IDistributedCache"/> without nulls or exceptions, for code on a request's path: a miss is
/// <see cref="CacheErrors.Miss"/>, and a store that fails is <see cref="CacheErrors.Unavailable"/>.
/// <code>
/// (string json, Errors&lt;CacheErrors.Miss, CacheErrors.Unavailable&gt;? error) = await cache.GetStringOrErrorAsync(key, cancellationToken);
/// </code>
/// The in-memory cache registered today never fails; this is for when a distributed one takes its place, so moving
/// to Redis can't turn a blip into a 500.
/// </summary>
public static class CacheOutcomeExtensions
{
    extension(IDistributedCache cache)
    {
        /// <summary>The string cached under <paramref name="key"/>, or why there isn't one.</summary>
        /// <param name="key">The key to read.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [ErrorAdapter]
        public async Task<Outcome<string, CacheErrors.Miss, CacheErrors.Unavailable>> GetStringOrErrorAsync(
            string key,
            CancellationToken cancellationToken)
        {
            try
            {
                return await cache.GetStringAsync(key, cancellationToken) is { } value
                    ? value
                    : new CacheErrors.Miss(key);
            }
            catch (Exception exception) when (IsStoreFailure(exception))
            {
                return new CacheErrors.Unavailable(exception);
            }
        }

        /// <summary>Caches <paramref name="value"/>, and returns null, or the store's failure.</summary>
        /// <param name="key">The key to write. An existing entry is replaced.</param>
        /// <param name="value">The text to store, usually JSON.</param>
        /// <param name="options">The options for the entry, including its expiry.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [ErrorAdapter]
        public async Task<CacheErrors.Unavailable?> SetStringOrErrorAsync(
            string key,
            string value,
            DistributedCacheEntryOptions options,
            CancellationToken cancellationToken)
        {
            try
            {
                await cache.SetStringAsync(key, value, options, cancellationToken);

                return null;
            }
            catch (Exception exception) when (IsStoreFailure(exception))
            {
                return new CacheErrors.Unavailable(exception);
            }
        }

        /// <summary>Removes what's cached under <paramref name="key"/>, if anything, and returns null, or the store's failure.</summary>
        /// <param name="key">The key to remove.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        [ErrorAdapter]
        public async Task<CacheErrors.Unavailable?> RemoveOrErrorAsync(
            string key,
            CancellationToken cancellationToken)
        {
            try
            {
                await cache.RemoveAsync(key, cancellationToken);

                return null;
            }
            catch (Exception exception) when (IsStoreFailure(exception))
            {
                return new CacheErrors.Unavailable(exception);
            }
        }
    }

    // What a store throws when it can't be reached or doesn't answer: a timeout (StackExchange.Redis's
    // RedisTimeoutException is one), a socket or I/O failure, the SQL Server cache's DbException, or one of
    // StackExchange.Redis's own, named by namespace so this app needn't reference Redis to recognise them. A cancellation
    // is the caller's, and anything else is a bug, so both still throw.
    private static bool IsStoreFailure(Exception exception) =>
        exception is TimeoutException or IOException or SocketException or DbException
        || exception.GetType().Namespace?.StartsWith("StackExchange.Redis", StringComparison.Ordinal) == true;
}
