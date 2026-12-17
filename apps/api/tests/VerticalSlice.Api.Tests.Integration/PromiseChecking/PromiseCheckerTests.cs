using CsCheck;
using static VerticalSlice.Kernel.PromiseStatements;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>Proves the checker catches a broken promise and reports the shortest sequence that breaks it.</summary>
public sealed class PromiseCheckerTests
{
    [Fact(DisplayName = "Promise checker: a broken promise fails with the shortest sequence that breaks it")]
    public void Broken_promise_is_shrunk()
    {
        PromiseChecker<Tally> checker = new PromiseChecker<Tally>()
            .Start(Gen.Const(() => new Tally()))
            .Describe(tally => $"a tally of {tally.Count}")
            .Input(Gen.Int[-5, 10]);

        string failure = checker.Invoking(c => c.Run()).Should().Throw<Exception>().Which.ToString();

        // Two additions past 10 are the least that can break it: one can add at most 10.
        failure.Should().Contain("Broken promise: \"it grows by that number\"")
            .And.Contain(" 2. a number is added")
            .And.NotContain(" 3. a number is added");
    }

    [Fact(DisplayName = "Promise checker: a promise kept everywhere passes and is reported as kept")]
    public void Kept_promises_are_reported()
    {
        PromiseReport report = new PromiseChecker<Tally>()
            .Start(Gen.Const(() => new Tally()))
            .Input(Gen.Int[1, 3])
            .Run(iterations: 200, maxSteps: 3);

        report.Declared.Should().Equal("it is never negative");
        report.Kept.Should().Contain(["it is never negative", "it grows by that number"]);
    }

    // Wraps around past 10: the bug the first test catches. Three additions of at most 3 never get there.
    private sealed class Tally : IHasPromises<Tally>
    {
        public int Count { get; private set; }

        public static void Promises(Promises<Tally> promises)
        {
            promises.Always("it is never negative", tally => tally.Count >= 0);

            promises.When("a number is added", (Tally tally, int number) =>
            {
                Given("the number is positive", number > 0);
                int before = tally.Count;

                tally.Add(number);

                Promise("it grows by that number", tally.Count == before + number);
            });
        }

        private void Add(int number) => Count = Count + number > 10 ? 0 : Count + number;
    }
}
