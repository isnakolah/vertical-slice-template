namespace VerticalSlice.Api;

/// <summary>What the cache adapter (<see cref="CacheOutcomeExtensions"/>) returns instead of a null or an exception.</summary>
public static class CacheErrors
{
    private const string Prefix = "cache.";

    /// <summary>
    /// Nothing is cached under the key: never there, expired or evicted. Handled where it's found (read as "start
    /// afresh"), so it never reaches a client.
    /// </summary>
    /// <param name="Key">The key that was looked up, for logs.</param>
    public sealed record Miss(string Key)
        : NotFoundError(Prefix + "miss", "Nothing is cached under the key")
    {
        public override string Detail => "Nothing is cached under this key, so the value is worked out again.";
    }

    /// <summary>
    /// The cache's store (Redis, SQL Server) didn't answer or refused the call. A request that can't be served safely
    /// without the cache, such as a retry with an <c>Idempotency-Key</c>, answers 503 with the usual <c>Retry-After</c>;
    /// one that can, such as sign-in's attempt count, carries on without it and logs a warning.
    /// </summary>
    /// <param name="Cause">What the store threw, for logs and traces only.</param>
    public sealed record Unavailable(Exception Cause)
        : UnavailableError(Prefix + "unavailable", "A service this request needs isn't available", Cause)
    {
        public override string Detail => "A service this request needs didn't answer, so nothing was done. Retry after the time in Retry-After.";
    }
}
