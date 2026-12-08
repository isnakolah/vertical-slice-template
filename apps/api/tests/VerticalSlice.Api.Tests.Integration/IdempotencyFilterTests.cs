using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// IdempotencyFilter's timing, which the endpoint tests can't control: what a retry gets while the first request runs,
/// here or on another server, and after it failed. The replay itself is covered over HTTP by HttpContractTests.
/// </summary>
public class IdempotencyFilterTests
{
    private readonly MemoryDistributedCache _cache = new(Options.Create(new MemoryDistributedCacheOptions()));
    private IDistributedCache _store;
    private HttpResponse? _lastResponse;

    public IdempotencyFilterTests() => _store = _cache;
    private readonly string _key = Guid.NewGuid().ToString();
    private int _runs;

    public sealed record Request(string Title);

    [Fact(DisplayName = "Idempotency: a retry while the first request is running is a 409, and doesn't run it again")]
    public async Task Retry_WhileRunning_IsInProgress()
    {
        TaskCompletionSource finish = new TaskCompletionSource();
        Task<int> first = SendAsync(async () => { await finish.Task; return TypedResults.Ok("done"); });

        int retry = await SendAsync(Ok);
        finish.SetResult();

        retry.Should().Be(StatusCodes.Status409Conflict);
        (await first).Should().Be(StatusCodes.Status200OK);
        _runs.Should().Be(1);
    }

    [Fact(DisplayName = "Idempotency: a first request running on another server is seen through the shared cache, as a 409")]
    public async Task Retry_OnAnotherServer_IsInProgress()
    {
        string? claim = null;

        // What the first server's claim looks like to the others.
        await SendAsync(async () => { claim = await _cache.GetStringAsync(CacheKey); return TypedResults.Ok("done"); });
        claim.Should().NotBeNull(because: "the key is claimed before the handler runs");
        await _cache.SetStringAsync(CacheKey, claim!);

        (await SendAsync(Ok)).Should().Be(StatusCodes.Status409Conflict);
        _runs.Should().Be(1);
    }

    [Fact(DisplayName = "Idempotency: a request that stopped with an exception leaves its key free to retry")]
    public async Task Retry_AfterAFault_RunsAgain()
    {
        Func<Task> first = () => SendAsync(() => throw new TimeoutException());
        await first.Should().ThrowAsync<TimeoutException>();

        (await SendAsync(Ok)).Should().Be(StatusCodes.Status200OK);
        _runs.Should().Be(2);
    }

    [Fact(DisplayName = "Idempotency: with the cache down, a keyed request is a 503 with Retry-After, and doesn't run")]
    public async Task CacheDown_IsUnavailable_AndDoesNotRun()
    {
        _store = new FailingDistributedCache();

        int status = await SendAsync(Ok);

        status.Should().Be(StatusCodes.Status503ServiceUnavailable);
        _lastResponse!.Headers.RetryAfter.ToString().Should().NotBeEmpty();
        _runs.Should().Be(0, because: "without the cache a retry can't be told from a first attempt");
    }

    private string CacheKey => $"idempotency:::{_key}";

    private static Task<IResult> Ok() => Task.FromResult<IResult>(TypedResults.Ok("done"));

    private async Task<int> SendAsync(Func<Task<IResult>> handler)
    {
        DefaultHttpContext http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddProblemDetails(options => options.CustomizeProblemDetails = context => ProblemDetailsConventions.Customize(context, typeBaseUri: null)).BuildServiceProvider(),
            Response = { Body = new MemoryStream() },
        };
        http.Request.Method = HttpMethods.Post;
        http.Request.Path = "/things";
        http.Request.Headers[IdempotencyFilter<Request>.HeaderName] = _key;

        IdempotencyFilter<Request> filter = new IdempotencyFilter<Request>(_store, TestUser.Nobody, NullLogger<IdempotencyFilter<Request>>.Instance);

        object? result = await filter.InvokeAsync(
            new DefaultEndpointFilterInvocationContext(http, new Request("Same")),
            async _ => { _runs++; return await handler(); });

        await ((IResult)result!).ExecuteAsync(http);
        _lastResponse = http.Response;

        return http.Response.StatusCode;
    }
}
