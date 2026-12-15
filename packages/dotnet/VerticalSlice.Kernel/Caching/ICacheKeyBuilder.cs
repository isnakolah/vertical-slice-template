namespace VerticalSlice.Kernel;

/// <summary>Builds the key a query's responses are cached under. Implementing it turns caching on for the query.</summary>
/// <typeparam name="TRequest">The query to cache.</typeparam>
public interface ICacheKeyBuilder<in TRequest>
{
    /// <summary>Gets how long a response is cached. The default is 5 minutes.</summary>
    TimeSpan Ttl => TimeSpan.FromMinutes(5);

    /// <summary>Builds the cache key for a request.</summary>
    /// <param name="request">The request to build the key for.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The key, or an empty string to skip the cache.</returns>
    /// <remarks>Include everything the response depends on, the caller too: requests with the same key share a response.</remarks>
    ValueTask<string> BuildAsync(TRequest request, CancellationToken cancellationToken);
}
