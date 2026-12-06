using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.Todos;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace VerticalSlice.Api.Tests.Integration;

public class CachingStepTests
{
    public sealed record Thing(string Name);

    private sealed class KeyIsTheRequest : ICacheKeyBuilder<string>
    {
        public ValueTask<string> BuildAsync(string request, CancellationToken cancellationToken) => ValueTask.FromResult(request);
    }

    private readonly IDistributedCache _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly RecordingLogger<CachingStep<string, Outcome<Thing, TodoErrors.NotFound>>> _logger = new();
    private int _handlerCalls;

    private CachingStep<string, Outcome<Thing, TodoErrors.NotFound>> Step() => new(new KeyIsTheRequest(), _cache, _logger);

    private Task<Outcome<Thing, TodoErrors.NotFound>> Send(Outcome<Thing, TodoErrors.NotFound> answer) =>
        Step().HandleAsync("key", _ =>
        {
            _handlerCalls++;
            return Task.FromResult(answer);
        }, CancellationToken.None);

    [Fact(DisplayName = "CachingStep: a second send is answered from the cache, without the handler")]
    public async Task Hit_SkipsTheHandler()
    {
        await Send(new Outcome<Thing, TodoErrors.NotFound>(new Thing("first")));

        Outcome<Thing, TodoErrors.NotFound> second = await Send(new Outcome<Thing, TodoErrors.NotFound>(new Thing("second")));

        _handlerCalls.Should().Be(1);
        (Thing thing, TodoErrors.NotFound? error) = second;
        error.Should().BeNull();
        thing.Should().Be(new Thing("first"));
    }

    [Fact(DisplayName = "CachingStep: an error isn't cached, so the next send runs the handler")]
    public async Task Error_IsNotCached()
    {
        await Send(new Outcome<Thing, TodoErrors.NotFound>(new TodoErrors.NotFound(default(TodoId))));
        await Send(new Outcome<Thing, TodoErrors.NotFound>(new Thing("after")));

        _handlerCalls.Should().Be(2);
    }

    [Fact(DisplayName = "CachingStep: an entry written before the success type changed is a miss, logged and overwritten")]
    public async Task UnreadableEntry_IsAMissAndIsRepaired()
    {
        await _cache.SetStringAsync("key", "{\"Name\": 42}");

        Outcome<Thing, TodoErrors.NotFound> outcome = await Send(new Outcome<Thing, TodoErrors.NotFound>(new Thing("fresh")));

        _handlerCalls.Should().Be(1);
        (Thing thing, TodoErrors.NotFound? error) = outcome;
        error.Should().BeNull();
        thing.Should().Be(new Thing("fresh"));
        _logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Warning);
        (await _cache.GetStringAsync("key")).Should().Contain("fresh");
    }

    [Fact(DisplayName = "CachingStep: a null entry is a miss")]
    public async Task NullEntry_IsAMiss()
    {
        await _cache.SetStringAsync("key", "null");

        await Send(new Outcome<Thing, TodoErrors.NotFound>(new Thing("fresh")));

        _handlerCalls.Should().Be(1);
        (await _cache.GetStringAsync("key")).Should().Contain("fresh");
    }
}
