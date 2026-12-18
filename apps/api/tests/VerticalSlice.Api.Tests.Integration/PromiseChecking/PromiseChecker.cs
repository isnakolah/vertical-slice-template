using System.Collections.Concurrent;
using System.Reflection;
using CsCheck;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>
/// Checks a type's promises by property-based testing. It starts from generated values, runs generated sequences of the
/// type's <c>When</c> blocks on them, and after every step checks each <c>Always</c> and <c>Once</c> promise. A block
/// that doesn't take the type, such as creation, runs on generated inputs by itself. A failure is shrunk by CsCheck to
/// the shortest sequence with the simplest inputs that still breaks the promise.
/// </summary>
/// <typeparam name="T">The type whose promises are checked.</typeparam>
/// <example>
/// <code>
/// PromiseReport report = new PromiseChecker&lt;Todo&gt;()
///     .Start(Todos)
///     .Input(Titles)
///     .Run();
/// </code>
/// </example>
public sealed class PromiseChecker<T> where T : class, IHasPromises<T>
{
    // Stands in for the value under test among a step's generated arguments, and is swapped for it when the step runs.
    private static readonly object Current = new CurrentValue();

    private readonly Promises<T> _promises = new();
    private readonly Dictionary<Type, Gen<object>> _inputs = [];
    private Gen<T>? _start;
    private Func<T, string> _describe = value => value.ToString() ?? typeof(T).Name;

    /// <summary>Initializes a checker with the promises <typeparamref name="T"/> declares.</summary>
    public PromiseChecker() => T.Promises(_promises);

    /// <summary>Sets how to generate the values each sequence starts from.</summary>
    /// <param name="start">The generator; each value is used by one sequence only, so it may be changed.</param>
    public PromiseChecker<T> Start(Gen<T> start)
    {
        _start = start;
        return this;
    }

    /// <summary>Adds a generator for a type that a <c>When</c> block takes.</summary>
    /// <typeparam name="TInput">The type it generates.</typeparam>
    /// <param name="input">The generator.</param>
    public PromiseChecker<T> Input<TInput>(Gen<TInput> input)
    {
        _inputs[typeof(TInput)] = input.Select(value => (object)value!);
        return this;
    }

    /// <summary>Sets how a starting value is shown in a failure.</summary>
    /// <param name="describe">Returns the value as one line, such as its status and line count.</param>
    public PromiseChecker<T> Describe(Func<T, string> describe)
    {
        _describe = describe;
        return this;
    }

    /// <summary>Runs every promise on generated values and sequences, and returns which promises were checked.</summary>
    /// <param name="iterations">How many sequences, and how many inputs for each block that doesn't take <typeparamref name="T"/>.</param>
    /// <param name="maxSteps">The longest sequence of steps, inclusive.</param>
    /// <returns>The promises declared, and those kept at least once.</returns>
    /// <exception cref="CsCheckException">A promise was broken; the message shows the shortest sequence that breaks it.</exception>
    public PromiseReport Run(long iterations = 2_000, int maxSteps = 12)
    {
        if (_start is null)
            throw new InvalidOperationException($"Call Start with a generator of {typeof(T).Name} first.");

        ConcurrentDictionary<string, byte> kept = new();

        using (PromiseStatements.ObserveKeptPromises(name => kept.TryAdd(name, 0)))
        {
            foreach (WhenBlock block in _promises.WhenBlocks.Where(block => !TakesValue(block)))
            {
                Arguments(block).Sample(
                    arguments => RunAlone(block, arguments),
                    iter: iterations,
                    print: arguments => $"{block.Name}({Show(arguments)})");
            }

            WhenBlock[] steps = [.. _promises.WhenBlocks.Where(TakesValue)];

            Gen<Step> step = Gen.Int[0, steps.Length - 1].SelectMany(index =>
                Arguments(steps[index]).Select(arguments => new Step(steps[index], arguments)));

            Gen<Sequence> sequences = Gen.Select(_start, step.Array[0, maxSteps], (start, chosen) =>
                new Sequence(start, _describe(start), chosen));

            sequences.Sample(
                sequence => RunSequence(sequence, name => kept.TryAdd(name, 0)),
                iter: iterations,
                print: sequence => sequence.ToString());
        }

        return new PromiseReport(typeof(T).Name, DeclaredNames(), kept.Keys.ToHashSet());
    }

    private static bool TakesValue(WhenBlock block) =>
        block.Body.Method.GetParameters().Any(parameter => parameter.ParameterType == typeof(T));

    private Gen<object[]> Arguments(WhenBlock block)
    {
        Gen<object[]> arguments = Gen.Const(Array.Empty<object>());

        foreach (ParameterInfo parameter in block.Body.Method.GetParameters())
        {
            Gen<object> input = parameter.ParameterType == typeof(T)
                ? Gen.Const(Current)
                : _inputs.TryGetValue(parameter.ParameterType, out Gen<object>? generator)
                    ? generator
                    : throw new InvalidOperationException(
                        $"\"{block.Name}\" takes a {parameter.ParameterType.Name} ({parameter.Name}): add .Input<{parameter.ParameterType.Name}>(...) to the checker.");

            arguments = Gen.Select(arguments, input, (before, next) => before.Append(next).ToArray());
        }

        return arguments;
    }

    private static void RunAlone(WhenBlock block, object[] arguments)
    {
        try
        {
            block.Body.DynamicInvoke(arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is InputNotCoveredException)
        {
            // Inputs the block doesn't cover: nothing to check.
        }
        catch (TargetInvocationException error) when (error.InnerException is BrokenPromiseException broken)
        {
            throw new PromiseBrokenException(broken.Promise, $"{block.Name}({Show(arguments)})");
        }
    }

    private void RunSequence(Sequence sequence, Action<string> onKept)
    {
        T value = sequence.Start;
        T?[] onceSince = new T?[_promises.OncePromises.Count];
        List<string> trace = [$"start: {sequence.StartDescription}"];

        CheckState(value, onceSince, trace, onKept);

        foreach (Step step in sequence.Steps)
        {
            object[] arguments = [.. step.Arguments.Select(argument => ReferenceEquals(argument, Current) ? value : argument)];
            trace.Add($"{step.Block.Name}({Show(step.Arguments)})");

            try
            {
                step.Block.Body.DynamicInvoke(arguments);
            }
            catch (TargetInvocationException error) when (error.InnerException is InputNotCoveredException notCovered)
            {
                trace[^1] += $"  [skipped: not \"{notCovered.Given}\"]";
                continue;
            }
            catch (TargetInvocationException error) when (error.InnerException is BrokenPromiseException broken)
            {
                throw new PromiseBrokenException(broken.Promise, Numbered(trace));
            }

            CheckState(value, onceSince, trace, onKept);
        }
    }

    // Checks every Always promise, and every Once promise whose condition has come true, against the value now.
    private void CheckState(T value, T?[] onceSince, List<string> trace, Action<string> onKept)
    {
        foreach (AlwaysPromise<T> always in _promises.AlwaysPromises)
        {
            if (!always.Condition(value))
                throw new PromiseBrokenException(always.Name, Numbered(trace));

            onKept(always.Name);
        }

        for (int i = 0; i < _promises.OncePromises.Count; i++)
        {
            OncePromise<T> once = _promises.OncePromises[i];

            if (onceSince[i] is null && once.Condition(value))
                onceSince[i] = PromiseStatements.Snapshot(value);

            if (onceSince[i] is not { } since || once.Then is null)
                continue;

            string name = OnceName(once);

            if (!once.Then(value, since))
                throw new PromiseBrokenException(name, Numbered(trace));

            onKept(name);
        }
    }

    private IReadOnlyList<string> DeclaredNames() =>
    [
        .. _promises.AlwaysPromises.Select(always => always.Name),
        .. _promises.OncePromises.Select(OnceName),
    ];

    private static string OnceName(OncePromise<T> once) => $"once {once.Name}, {once.ThenName}";

    private static string Numbered(List<string> trace) =>
        string.Join(Environment.NewLine, trace.Select((line, index) => index == 0 ? $"   {line}" : $"{index,2}. {line}"));

    private static string Show(object[] arguments) =>
        string.Join(", ", arguments.Select(argument => argument switch
        {
            _ when ReferenceEquals(argument, Current) => "it",
            IStronglyTypedId id => $"#{id.Value}",
            System.Collections.IEnumerable items and not string => $"[{items.Cast<object>().Count()} items]",
            DateTime time => time.ToString("yyyy-MM-dd HH:mm"),
            _ => argument?.ToString() ?? "null",
        }));

    private sealed class CurrentValue;

    private sealed record Step(WhenBlock Block, object[] Arguments);

    private sealed record Sequence(T Start, string StartDescription, Step[] Steps)
    {
        public override string ToString() =>
            string.Join(Environment.NewLine,
                [$"start: {StartDescription}", .. Steps.Select((step, index) => $"{index + 1,2}. {step.Block.Name}({Show(step.Arguments)})")]);
    }
}

/// <summary>Which of a type's promises the checker declared and saw kept.</summary>
/// <param name="TypeName">The type, as its promise snapshot is named.</param>
/// <param name="Declared">The <c>Always</c> and <c>Once</c> promises, which exist without running anything.</param>
/// <param name="Kept">Every promise kept at least once, including those stated inside <c>When</c> blocks.</param>
public sealed record PromiseReport(string TypeName, IReadOnlyList<string> Declared, IReadOnlySet<string> Kept);

/// <summary>Represents a promise broken by a generated input or sequence.</summary>
/// <param name="promise">The promise as a sentence.</param>
/// <param name="sequence">What ran, one step a line.</param>
public sealed class PromiseBrokenException(string promise, string sequence)
    : Exception($"Broken promise: \"{promise}\"{Environment.NewLine}{sequence}")
{
    /// <summary>Gets the promise that was broken.</summary>
    public string Promise { get; } = promise;
}
