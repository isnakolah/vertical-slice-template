using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace VerticalSlice.Api.Tests.Integration.Features.Auth;

/// <summary>
/// <see cref="PasswordHasher"/> without the web host: the configured cost, the rehash signal for hashes made at a lower
/// cost, and the same work for a password that has no usable hash to check against.
/// </summary>
public class PasswordHasherTests
{
    private const string Password = "Correct-Horse-Battery-9";

    private static PasswordHasher Hasher(int iterations) =>
        new(Options.Create(new PasswordHashingSettings { Iterations = iterations }));

    [Fact(DisplayName = "PasswordHasher: a new hash records the configured iteration count")]
    public void HashPassword_UsesConfiguredIterations()
    {
        string hash = Hasher(iterations: 2_000).HashPassword(Password);

        hash.Should().StartWith("2000.");
    }

    [Fact(DisplayName = "PasswordHasher: PasswordHashingSettings defaults to 600,000 iterations")]
    public void Settings_DefaultTo600000()
    {
        new PasswordHashingSettings().Iterations.Should().Be(600_000);
    }

    [Fact(DisplayName = "PasswordHasher: the right password for a hash at the configured count is Succeeded")]
    public void Verify_CurrentCost_Succeeds()
    {
        PasswordHasher hasher = Hasher(iterations: 2_000);

        hasher.VerifyPassword(hasher.HashPassword(Password), Password).Should().Be(PasswordVerification.Succeeded);
    }

    [Fact(DisplayName = "PasswordHasher: the right password for a hash below the configured count asks for a rehash")]
    public void Verify_LowerCost_NeedsRehash()
    {
        string oldHash = Hasher(iterations: 1_000).HashPassword(Password);

        Hasher(iterations: 2_000).VerifyPassword(oldHash, Password).Should().Be(PasswordVerification.SucceededRehashNeeded);
    }

    [Fact(DisplayName = "PasswordHasher: a wrong password is Failed, never a rehash, whatever the hash's cost")]
    public void Verify_WrongPassword_Fails()
    {
        string oldHash = Hasher(iterations: 1_000).HashPassword(Password);
        PasswordHasher hasher = Hasher(iterations: 2_000);

        hasher.VerifyPassword(oldHash, "Wrong-Password-1").Should().Be(PasswordVerification.Failed);
        hasher.VerifyPassword(hasher.HashPassword(Password), "Wrong-Password-1").Should().Be(PasswordVerification.Failed);
    }

    [Theory(DisplayName = "PasswordHasher: a stored hash that isn't in the format, such as a provider account's empty one, is Failed")]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("0.c2FsdA==.a2V5")]
    [InlineData("1000.not base64.a2V5")]
    public void Verify_MalformedHash_Fails(string storedHash)
    {
        Hasher(iterations: 2_000).VerifyPassword(storedHash, Password).Should().Be(PasswordVerification.Failed);
    }

    [Fact(DisplayName = "PasswordHasher: an empty stored hash and no hash at all take as long as a wrong password")]
    public void Verify_NoUsableHash_TakesAsLongAsWrongPassword()
    {
        // Enough work per call that a skipped derivation (microseconds) can't hide in scheduling noise (~1 ms).
        PasswordHasher hasher = Hasher(iterations: 50_000);
        string hash = hasher.HashPassword(Password);

        Action[] cases =
        [
            () => hasher.VerifyPassword(hash, "Wrong-Password-1"),
            () => hasher.VerifyPassword(string.Empty, "Wrong-Password-1"),
            () => hasher.SimulateVerification("Wrong-Password-1"),
        ];

        // Interleaved, so a burst of load from tests running alongside slows every case alike.
        List<double>[] samples = [[], [], []];

        foreach (Action warmUp in cases)
            warmUp();

        for (int round = 0; round < 9; round++)
            for (int i = 0; i < cases.Length; i++)
                samples[i].Add(Milliseconds(cases[i]));

        double wrongPassword = Median(samples[0]);

        // A skipped derivation answers about 1,000 times faster; half to double leaves room for a busy machine.
        Median(samples[1]).Should().BeInRange(wrongPassword * 0.5, wrongPassword * 2,
            because: "an account with no password must not answer faster than one with the wrong password");
        Median(samples[2]).Should().BeInRange(wrongPassword * 0.5, wrongPassword * 2,
            because: "an unknown email must not answer faster than a wrong password");
    }

    private static double Milliseconds(Action action)
    {
        long start = Stopwatch.GetTimestamp();
        action();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static double Median(List<double> samples) => samples.Order().ElementAt(samples.Count / 2);
}
