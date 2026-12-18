namespace VerticalSlice.Kernel;

/// <summary>Collects what a type promises: rules that always hold, rules that can't be undone, and what each operation does.</summary>
/// <typeparam name="T">The type the promises are about.</typeparam>
/// <remarks>
/// Each promise has a name, written as a sentence ("its total is the sum of its lines"), that a failure quotes and that
/// the type's promise snapshot lists. Inside a <c>When</c> block, state each promise with <see cref="PromiseStatements.Promise"/>.
/// </remarks>
public sealed class Promises<T> where T : class
{
    private readonly List<AlwaysPromise<T>> _always = [];
    private readonly List<OncePromise<T>> _once = [];
    private readonly List<WhenBlock> _when = [];

    /// <summary>Gets the rules that hold for every value, before and after every operation.</summary>
    public IReadOnlyList<AlwaysPromise<T>> AlwaysPromises => _always;

    /// <summary>Gets the rules that, once a condition is true, keep a second one true from then on.</summary>
    public IReadOnlyList<OncePromise<T>> OncePromises => _once;

    /// <summary>Gets the blocks that run an operation on any inputs and state what it promises.</summary>
    public IReadOnlyList<WhenBlock> WhenBlocks => _when;

    /// <summary>Adds a rule that holds for every value, before and after every operation.</summary>
    /// <param name="name">The rule as a sentence, such as <c>"its total is the sum of its lines"</c>.</param>
    /// <param name="condition">The check, <see langword="true"/> when the rule holds.</param>
    public void Always(string name, Func<T, bool> condition) => _always.Add(new AlwaysPromise<T>(name, condition));

    /// <summary>Starts a rule that can't be undone: once <paramref name="condition"/> is true, what follows stays true.</summary>
    /// <param name="name">What becomes true, such as <c>"it is decided"</c>.</param>
    /// <param name="condition">The check, <see langword="true"/> from the moment it happens.</param>
    /// <returns>The rule, to finish with <see cref="OncePromise{T}.ThenAlways(string, Func{T, bool})"/>.</returns>
    public OncePromise<T> Once(string name, Func<T, bool> condition)
    {
        OncePromise<T> promise = new(name, condition);
        _once.Add(promise);

        return promise;
    }

    /// <summary>Adds a block that, for any one input, runs an operation and states what it promises.</summary>
    /// <typeparam name="T1">The type of the input.</typeparam>
    /// <param name="name">What happens, such as <c>"a claim is paid"</c>.</param>
    /// <param name="body">The block: arrange, act, then <see cref="PromiseStatements.Promise"/> each result.</param>
    public void When<T1>(string name, Action<T1> body) => _when.Add(new WhenBlock(name, body));

    /// <summary>Adds a block that, for any two inputs, runs an operation and states what it promises.</summary>
    /// <typeparam name="T1">The type of the first input.</typeparam>
    /// <typeparam name="T2">The type of the second input.</typeparam>
    /// <param name="name">What happens, such as <c>"a claim is submitted"</c>.</param>
    /// <param name="body">The block: arrange, act, then <see cref="PromiseStatements.Promise"/> each result.</param>
    public void When<T1, T2>(string name, Action<T1, T2> body) => _when.Add(new WhenBlock(name, body));

    /// <summary>Adds a block that, for any three inputs, runs an operation and states what it promises.</summary>
    /// <typeparam name="T1">The type of the first input.</typeparam>
    /// <typeparam name="T2">The type of the second input.</typeparam>
    /// <typeparam name="T3">The type of the third input.</typeparam>
    /// <param name="name">What happens, such as <c>"an admin approves a claim"</c>.</param>
    /// <param name="body">The block: arrange, act, then <see cref="PromiseStatements.Promise"/> each result.</param>
    public void When<T1, T2, T3>(string name, Action<T1, T2, T3> body) => _when.Add(new WhenBlock(name, body));

    /// <summary>Adds a block that, for any four inputs, runs an operation and states what it promises.</summary>
    /// <typeparam name="T1">The type of the first input.</typeparam>
    /// <typeparam name="T2">The type of the second input.</typeparam>
    /// <typeparam name="T3">The type of the third input.</typeparam>
    /// <typeparam name="T4">The type of the fourth input.</typeparam>
    /// <param name="name">What happens, such as <c>"an admin rejects a claim"</c>.</param>
    /// <param name="body">The block: arrange, act, then <see cref="PromiseStatements.Promise"/> each result.</param>
    public void When<T1, T2, T3, T4>(string name, Action<T1, T2, T3, T4> body) => _when.Add(new WhenBlock(name, body));
}

/// <summary>A rule that holds for every value of a type.</summary>
/// <typeparam name="T">The type the rule is about.</typeparam>
/// <param name="Name">The rule as a sentence.</param>
/// <param name="Condition">The check, <see langword="true"/> when the rule holds.</param>
public sealed record AlwaysPromise<T>(string Name, Func<T, bool> Condition);

/// <summary>A rule that can't be undone: once its condition is true, its consequence stays true from then on.</summary>
/// <typeparam name="T">The type the rule is about.</typeparam>
/// <param name="Name">What becomes true, such as <c>"it is decided"</c>.</param>
/// <param name="Condition">The check, <see langword="true"/> from the moment it happens.</param>
public sealed record OncePromise<T>(string Name, Func<T, bool> Condition) where T : class
{
    /// <summary>Gets what stays true from then on, as a sentence; <see langword="null"/> until it's set.</summary>
    public string? ThenName { get; private set; }

    /// <summary>Gets the check of what stays true, given the value now and as it was when the condition became true.</summary>
    public Func<T, T, bool>? Then { get; private set; }

    /// <summary>Sets what stays true from the moment the condition becomes true.</summary>
    /// <param name="name">What stays true, such as <c>"it is never paid"</c>.</param>
    /// <param name="condition">The check of the value now, <see langword="true"/> when it holds.</param>
    public void ThenAlways(string name, Func<T, bool> condition) => ThenAlways(name, (now, _) => condition(now));

    /// <summary>Sets what stays true, compared with the value as it was when the condition became true.</summary>
    /// <param name="name">What stays true, such as <c>"its lines and total never change"</c>.</param>
    /// <param name="condition">The check, given the value now and as it was then, <see langword="true"/> when it holds.</param>
    public void ThenAlways(string name, Func<T, T, bool> condition)
    {
        ThenName = name;
        Then = condition;
    }
}

/// <summary>A block that runs an operation on any inputs and states what it promises.</summary>
/// <param name="Name">What happens, such as <c>"a claim is paid"</c>.</param>
/// <param name="Body">The block; its parameters are the inputs the checker generates.</param>
public sealed record WhenBlock(string Name, Delegate Body);
