using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using VerticalSlice.Api.Features.Auth;

namespace VerticalSlice.Api.Tests.Integration.Features.Auth;

/// <summary><see cref="SignInThrottle"/> with a clock the test moves: when an email locks, for how long, and what clears it.</summary>
public class SignInThrottleTests
{
    private const string Email = "ada@example.com";

    private readonly TestClock _clock = new TestClock(new DateTime(2026, 12, 7, 9, 0, 0, DateTimeKind.Utc));
    private readonly SignInThrottle _throttle;

    public SignInThrottleTests()
    {
        _throttle = new SignInThrottle(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            _clock,
            Options.Create(new SignInThrottleSettings()),
            NullLogger<SignInThrottle>.Instance);
    }

    [Fact(DisplayName = "SignInThrottle: with the cache down it fails open, never locking and never throwing")]
    public async Task CacheDown_FailsOpen()
    {
        SignInThrottle throttle = new SignInThrottle(new FailingDistributedCache(), _clock, Options.Create(new SignInThrottleSettings()), NullLogger<SignInThrottle>.Instance);

        for (int i = 0; i < 10; i++)
            await throttle.RecordFailureAsync(Email, CancellationToken.None);

        (await throttle.CheckAsync(Email, CancellationToken.None)).Should().BeNull(because: "a cache outage mustn't stop everyone signing in");
        await throttle.Invoking(t => t.ResetAsync(Email, CancellationToken.None)).Should().NotThrowAsync();
    }

    [Fact(DisplayName = "SignInThrottle: a failure the store didn't cause is a bug, and still throws")]
    public async Task NonStoreFailure_Throws()
    {
        SignInThrottle throttle = new SignInThrottle(new FailingDistributedCache(() => new InvalidOperationException("bug")), _clock, Options.Create(new SignInThrottleSettings()), NullLogger<SignInThrottle>.Instance);

        await throttle.Invoking(t => t.CheckAsync(Email, CancellationToken.None)).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact(DisplayName = "SignInThrottle: four failures don't lock; the fifth locks the next attempt for 1 minute")]
    public async Task FifthFailure_LocksForOneMinute()
    {
        await Fail(times: 4);
        (await _throttle.CheckAsync(Email, CancellationToken.None)).Should().BeNull();

        await Fail(times: 1);
        AuthErrors.TooManyAttempts? lockout = await _throttle.CheckAsync(Email, CancellationToken.None);

        lockout.Should().NotBeNull();
        lockout!.RetryAfter.Should().Be(TimeSpan.FromMinutes(1));
    }

    [Fact(DisplayName = "SignInThrottle: the lockout ends on time, and the next failure locks for twice as long")]
    public async Task FailureAfterLockout_DoublesIt()
    {
        await Fail(times: 5);

        _clock.Advance(TimeSpan.FromSeconds(59));
        (await _throttle.CheckAsync(Email, CancellationToken.None))!.RetryAfter.Should().Be(TimeSpan.FromSeconds(1));

        _clock.Advance(TimeSpan.FromSeconds(1));
        (await _throttle.CheckAsync(Email, CancellationToken.None)).Should().BeNull();

        await Fail(times: 1);
        (await _throttle.CheckAsync(Email, CancellationToken.None))!.RetryAfter.Should().Be(TimeSpan.FromMinutes(2));
    }

    [Fact(DisplayName = "SignInThrottle: doubling stops at 15 minutes")]
    public async Task Lockout_IsCappedAtFifteenMinutes()
    {
        await Fail(times: 5);                         // 1 min

        foreach (int _ in Enumerable.Range(0, 6))     // 2, 4, 8, 15, 15, 15
        {
            _clock.Advance(TimeSpan.FromMinutes(15));
            await Fail(times: 1);
        }

        (await _throttle.CheckAsync(Email, CancellationToken.None))!.RetryAfter.Should().Be(TimeSpan.FromMinutes(15));
    }

    [Fact(DisplayName = "SignInThrottle: a reset forgets the failures and lifts a lockout")]
    public async Task Reset_ClearsEverything()
    {
        await Fail(times: 5);
        await _throttle.ResetAsync(Email, CancellationToken.None);

        (await _throttle.CheckAsync(Email, CancellationToken.None)).Should().BeNull();

        await Fail(times: 4);
        (await _throttle.CheckAsync(Email, CancellationToken.None)).Should().BeNull(because: "the count started again from zero");
    }

    [Fact(DisplayName = "SignInThrottle: each email is counted on its own")]
    public async Task Emails_AreCountedSeparately()
    {
        await Fail(times: 5);

        (await _throttle.CheckAsync("grace@example.com", CancellationToken.None)).Should().BeNull();
    }

    private async Task Fail(int times)
    {
        for (int i = 0; i < times; i++)
            await _throttle.RecordFailureAsync(Email, CancellationToken.None);
    }

    private sealed class TestClock(DateTime start) : IDateTimeService
    {
        public DateTime UtcNow { get; private set; } = start;

        public void Advance(TimeSpan by) => UtcNow += by;
    }
}
