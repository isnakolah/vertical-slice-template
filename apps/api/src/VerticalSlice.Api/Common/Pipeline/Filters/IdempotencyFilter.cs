using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace VerticalSlice.Api;

/// <summary>
/// Makes a POST or PATCH safe to retry when the client sends an <c>Idempotency-Key</c> (the IETF idempotency-key draft,
/// Stripe's pattern). The first response the handler gives for a key is kept for 24 hours and replayed, byte for byte,
/// to a retry with the same key and the same request; the replay carries <c>Idempotent-Replayed: true</c>. A retry
/// while the first is still running gets 409 <see cref="IdempotencyErrors.InProgress"/>, and the same key with a
/// different request gets 422 <see cref="IdempotencyErrors.KeyReused"/>. Without the header nothing changes.
/// </summary>
/// <remarks>
/// Keys are scoped by organization and user, so one caller can never see another's stored response. Anonymous callers
/// can't be told apart, and the responses they get are often tokens, which mustn't be stored: those requests are
/// <see cref="INotReplayableRequest"/>s, and have no <c>Idempotency-Key</c>. It runs inside validation, so a request that
/// breaks its rules isn't stored and can be fixed and resent with the same key.
/// <para>
/// Claims and responses live in the distributed cache. Within one instance a key runs once. Behind a load balancer, with a
/// shared cache, a retry that reaches another instance while the first is running is refused too, except when both arrive
/// within the moment it takes to write the claim, because the cache has no atomic "add if missing". Where that matters,
/// keep a unique index on what mustn't be duplicated, as the rest of the app does.
/// </para>
/// <para>
/// Fails closed: when the cache's store is down, a request with a key gets 503 <see cref="CacheErrors.Unavailable"/>
/// with <c>Retry-After</c> before its handler runs, because without the cache a retry couldn't be told from a first
/// attempt. A request without a key never touches the cache.
/// </para>
/// </remarks>
/// <param name="cache">The cache for claims and responses, shared by every server.</param>
/// <param name="currentUser">The user the key belongs to.</param>
/// <param name="logger">The logger.</param>
[SkipsWhenImplemented(typeof(INotReplayableRequest))]
[AppliesToMethods("Post", "Patch")]
[FailsWith(typeof(IdempotencyErrors.KeyInvalid), typeof(IdempotencyErrors.InProgress), typeof(IdempotencyErrors.KeyReused), typeof(CacheErrors.Unavailable))]
public sealed class IdempotencyFilter<TRequest>(
        IDistributedCache cache,
        ICurrentUserService currentUser,
        ILogger<IdempotencyFilter<TRequest>> logger
    ) : IEndpointFilter
    where TRequest : class
{
    /// <summary>The request header that carries the client's key: <see cref="IdempotencyHeaders.Key"/>.</summary>
    public const string HeaderName = IdempotencyHeaders.Key;

    /// <summary>The response header that marks a replay: <see cref="IdempotencyHeaders.Replayed"/>.</summary>
    public const string ReplayedHeaderName = IdempotencyHeaders.Replayed;
    private const int MaxKeyLength = 255;
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    // How long a claim outlives an instance that stopped before it could store a response or take the claim back.
    private static readonly TimeSpan ClaimLifetime = TimeSpan.FromMinutes(2);
    private static readonly ConcurrentDictionary<string, byte> InFlight = new();

    /// <inheritdoc/>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        HttpContext http = context.HttpContext;

        if (!http.Request.Headers.TryGetValue(HeaderName, out Microsoft.Extensions.Primitives.StringValues values))
            return await next(context);

        string key = values.ToString().Trim();

        if (key.Length is 0 or > MaxKeyLength || values.Count > 1)
            return new IdempotencyErrors.KeyInvalid().ToProblem();

        string scope = $"idempotency:{currentUser.OrganizationId}:{currentUser.UserId}:{key}";
        string fingerprint = Fingerprint(http, context.Request<TRequest>());

        // Claimed before the stored response is read. The other way around, a first request that finished in between
        // would be missed, and the retry would run it again.
        if (!InFlight.TryAdd(scope, 0))
            return new IdempotencyErrors.InProgress().ToProblem();

        bool claimed = false;

        try
        {
            Outcome<string, CacheErrors.Miss, CacheErrors.Unavailable> lookup = await cache.GetStringOrErrorAsync(scope, http.RequestAborted);

            if (lookup.TryGetValue(out string? stored, out Errors<CacheErrors.Miss, CacheErrors.Unavailable>? lookupError))
                return AnswerFrom(JsonSerializer.Deserialize<StoredResponse>(stored)!, fingerprint);

            // A miss is the key's first use and carries on below; a store that's down can't tell a retry from it.
            if (lookupError is CacheErrors.Unavailable readUnavailable)
                return readUnavailable.ToProblem();

            CacheErrors.Unavailable? claimError = await StoreAsync(scope, StoredResponse.Claim(fingerprint), ClaimLifetime);

            if (claimError is CacheErrors.Unavailable)
                return claimError.ToProblem();

            claimed = true;

            object? result = await next(context);

            if (result is not IResult executable)
                return result;

            StoredResponse captured = await CaptureAsync(http, executable, fingerprint);

            // The handler has run, so its answer goes back whatever happens here. Unstored, a retry within the claim's
            // lifetime still gets 409 InProgress, rather than running the handler twice, so the claim is left to expire.
            CacheErrors.Unavailable? storeError = await StoreAsync(scope, captured, Retention);

            if (storeError is CacheErrors.Unavailable)
                logger.LogWarning(storeError.Cause, "Idempotent response not stored: the cache is unavailable; a retry after {ClaimLifetime} runs the request again", ClaimLifetime);

            claimed = false;

            return new ReplayResult(captured, isReplay: false);
        }
        finally
        {
            // Nothing was stored, so the request can be retried with the same key at once.
            if (claimed && await cache.RemoveOrErrorAsync(scope, CancellationToken.None) is { } removeError)
                logger.LogWarning(removeError.Cause, "Idempotency claim not released: the cache is unavailable; the key is refused until the claim expires");

            InFlight.TryRemove(scope, out _);
        }
    }

    private static IResult AnswerFrom(StoredResponse stored, string fingerprint)
    {
        if (stored.Fingerprint != fingerprint)
            return new IdempotencyErrors.KeyReused().ToProblem();

        return stored.IsClaim
            ? new IdempotencyErrors.InProgress().ToProblem()
            : new ReplayResult(stored);
    }

    // Not the request's token: once the handler runs, its response is kept even if the client goes away.
    private Task<CacheErrors.Unavailable?> StoreAsync(string scope, StoredResponse response, TimeSpan lifetime) =>
        cache.SetStringOrErrorAsync(scope, JsonSerializer.Serialize(response), new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = lifetime }, CancellationToken.None);

    // The method, path and bound request (route values and body), so the same key on another request is caught.
    private static string Fingerprint(HttpContext http, TRequest request)
    {
        string text = $"{http.Request.Method} {http.Request.Path}\n{JsonSerializer.Serialize(request)}";

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    // Runs the result against a buffer instead of the wire, so its status, headers and body can be kept and replayed.
    private static async Task<StoredResponse> CaptureAsync(HttpContext http, IResult result, string fingerprint)
    {
        Stream original = http.Response.Body;
        using MemoryStream buffer = new MemoryStream();
        http.Response.Body = buffer;

        try
        {
            await result.ExecuteAsync(http);
        }
        finally
        {
            http.Response.Body = original;
        }

        return new StoredResponse(
            fingerprint,
            http.Response.StatusCode,
            http.Response.ContentType,
            http.Response.Headers.Location.ToString() is { Length: > 0 } location ? location : null,
            http.Response.Headers.ETag.ToString() is { Length: > 0 } etag ? etag : null,
            buffer.ToArray());
    }

    /// <summary>The first response for a key, or, with no status yet, the claim of the request that's producing it.</summary>
    private sealed record StoredResponse(string Fingerprint, int Status, string? ContentType, string? Location, string? ETag, byte[] Body)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsClaim => Status == 0;

        public static StoredResponse Claim(string fingerprint) => new(fingerprint, Status: 0, ContentType: null, Location: null, ETag: null, Body: []);
    }

    private sealed class ReplayResult(StoredResponse response, bool isReplay = true) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            HttpResponse http = httpContext.Response;
            http.StatusCode = response.Status;

            if (response.ContentType is not null)
                http.ContentType = response.ContentType;

            if (response.Location is not null)
                http.Headers.Location = response.Location;

            if (response.ETag is not null)
                http.Headers.ETag = response.ETag;

            if (isReplay)
                http.Headers[ReplayedHeaderName] = "true";

            await http.Body.WriteAsync(response.Body, httpContext.RequestAborted);
        }
    }
}

/// <summary>
/// A request whose response is never kept for an <c>Idempotency-Key</c>: it holds tokens, or its callers are anonymous, so
/// one's key could be answered with another's response. Retrying is safe without one: signing in again only makes another
/// session, and registering again is a 409.
/// </summary>
public interface INotReplayableRequest;
