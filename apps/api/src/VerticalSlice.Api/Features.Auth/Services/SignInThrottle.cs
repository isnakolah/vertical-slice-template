using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using VerticalSlice.Api.Features.Auth;

namespace VerticalSlice.Api;

/// <summary>
/// <see cref="ISignInThrottle"/> over the app's <see cref="IDistributedCache"/>: in memory by default, shared between
/// instances once a distributed one (Redis, SQL Server) is registered in its place, as for idempotency keys.
/// </summary>
/// <remarks>
/// <para>
/// Read, then written: two failures at the same instant can both count as one. The lockout still comes, a failure or
/// two late, and the per-IP rate limit bounds how many requests can race.
/// </para>
/// <para>
/// Fails open: when the cache's store is down, sign-in carries on without the lockout, and each skipped check or count
/// is logged as a warning. A cache outage then can't stop everyone signing in; the per-IP rate limit
/// (<c>[PasswordRateLimited]</c>) still bounds how fast a guesser can go while it lasts.
/// </para>
/// </remarks>
/// <param name="cache">The cache that holds the counts.</param>
/// <param name="clock">The clock.</param>
/// <param name="settings">The limits and lockout times.</param>
/// <param name="logger">The logger.</param>
public sealed class SignInThrottle(
        IDistributedCache cache,
        IDateTimeService clock,
        IOptions<SignInThrottleSettings> settings,
        ILogger<SignInThrottle> logger
    ) : ISignInThrottle
{
    /// <param name="Failures">Failed sign-ins in a row since the last success or reset.</param>
    /// <param name="Lockouts">Lockouts since then: each doubles the next.</param>
    /// <param name="LockedUntil">When the current or last lockout ends.</param>
    private sealed record State(int Failures, int Lockouts, DateTime? LockedUntil)
    {
        public static readonly State None = new State(Failures: 0, Lockouts: 0, LockedUntil: null);
    }

    private SignInThrottleSettings Settings => settings.Value;

    /// <inheritdoc />
    public async Task<AuthErrors.TooManyAttempts?> CheckAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        (State state, CacheErrors.Unavailable? error) = await ReadAsync(normalizedEmail, cancellationToken);

        if (error is CacheErrors.Unavailable)
        {
            LogSkipped(error, "checked");
            return null;
        }

        DateTime now = clock.UtcNow;

        return state.LockedUntil is { } until && until > now
            ? new AuthErrors.TooManyAttempts(RetryAfter: until - now)
            : null;
    }

    /// <inheritdoc />
    public async Task RecordFailureAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        (State state, CacheErrors.Unavailable? error) = await ReadAsync(normalizedEmail, cancellationToken);

        if (error is CacheErrors.Unavailable)
        {
            LogSkipped(error, "counted");
            return;
        }

        State failed = state with { Failures = state.Failures + 1 };

        // The failure that reaches the limit locks the next attempt; once an email has been locked, every further
        // failure locks it again, for twice as long.
        State next = failed.Lockouts > 0 || failed.Failures >= Settings.MaxFailures
            ? failed with { Lockouts = failed.Lockouts + 1, LockedUntil = clock.UtcNow + LockoutAfter(failed.Lockouts) }
            : failed;

        CacheErrors.Unavailable? writeError = await cache.SetStringOrErrorAsync(
            key: Key(normalizedEmail),
            value: JsonSerializer.Serialize(next),
            options: new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Max(Settings.ForgetAfter, Settings.MaxLockout) },
            cancellationToken: cancellationToken);

        if (writeError is CacheErrors.Unavailable)
            LogSkipped(writeError, "counted");
    }

    /// <inheritdoc />
    public async Task ResetAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        CacheErrors.Unavailable? error = await cache.RemoveOrErrorAsync(Key(normalizedEmail), cancellationToken);

        // The count then expires by itself (ForgetAfter), so a lockout can outlast a successful sign-in by that long.
        if (error is CacheErrors.Unavailable)
            LogSkipped(error, "reset");
    }

    /// <summary>The lockout that follows <paramref name="earlierLockouts"/> others: the first, doubled each time, capped.</summary>
    private TimeSpan LockoutAfter(int earlierLockouts)
    {
        double milliseconds = Settings.FirstLockout.TotalMilliseconds * Math.Pow(2, earlierLockouts);

        return TimeSpan.FromMilliseconds(Math.Min(milliseconds, Settings.MaxLockout.TotalMilliseconds));
    }

    private async Task<Outcome<State, CacheErrors.Unavailable>> ReadAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        (string stored, Errors<CacheErrors.Miss, CacheErrors.Unavailable>? error) = await cache.GetStringOrErrorAsync(Key(normalizedEmail), cancellationToken);

        if (error != null)
            return error switch
            {
                // Never failed, or forgotten since: a clean slate.
                CacheErrors.Miss => State.None,
                CacheErrors.Unavailable unavailable => unavailable,
            };

        return StateFrom(stored);
    }

    // An entry written in an older shape, or damaged, reads as a clean slate: the next failure writes a good one.
    [ErrorAdapter]
    private State StateFrom(string stored)
    {
        try
        {
            return JsonSerializer.Deserialize<State>(stored) ?? State.None;
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Sign-in throttle entry is unreadable; counting from zero");
            return State.None;
        }
    }

    private void LogSkipped(CacheErrors.Unavailable error, string action) =>
        logger.LogWarning(error.Cause, "Sign-in attempt not {Action}: the cache is unavailable, so the lockout is off until it's back", action);

    // A hash, so the cache never holds email addresses.
    private static string Key(string normalizedEmail) =>
        "sign-in-throttle:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail)));

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first > second ? first : second;
}
