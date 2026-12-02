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
/// Keys are scoped by organization and user, so one caller can never see another's stored response. It runs inside
/// validation, so a request that breaks its rules isn't stored and can be fixed and resent with the same key. Stored
/// responses live in the distributed cache; the in-flight check is per instance.
/// </remarks>
[AppliesToMethods("Post", "Patch")]
[FailsWith(typeof(IdempotencyErrors.KeyInvalid), typeof(IdempotencyErrors.InProgress), typeof(IdempotencyErrors.KeyReused))]
public sealed class IdempotencyFilter<TRequest>(
        IDistributedCache cache,
        ICurrentUserService currentUser
    ) : IEndpointFilter
    where TRequest : class
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayedHeaderName = "Idempotent-Replayed";
    private const int MaxKeyLength = 255;
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);
    private static readonly ConcurrentDictionary<string, byte> InFlight = new();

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

        if (await cache.GetStringAsync(scope, http.RequestAborted) is { } stored)
        {
            StoredResponse response = JsonSerializer.Deserialize<StoredResponse>(stored)!;

            return response.Fingerprint == fingerprint
                ? new ReplayResult(response)
                : new IdempotencyErrors.KeyReused().ToProblem();
        }

        if (!InFlight.TryAdd(scope, 0))
            return new IdempotencyErrors.InProgress().ToProblem();

        try
        {
            object? result = await next(context);

            if (result is not IResult executable)
                return result;

            StoredResponse captured = await CaptureAsync(http, executable, fingerprint);

            // Not the request's token: once the handler has run, its response is kept even if the client went away.
            await cache.SetStringAsync(scope, JsonSerializer.Serialize(captured), new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Retention }, CancellationToken.None);

            return new ReplayResult(captured, isReplay: false);
        }
        finally
        {
            InFlight.TryRemove(scope, out _);
        }
    }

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

    private sealed record StoredResponse(string Fingerprint, int Status, string? ContentType, string? Location, string? ETag, byte[] Body);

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
