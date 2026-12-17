using System.Reflection;

namespace VerticalSlice.Kernel;

/// <summary>Provides the statements used inside a <c>When</c> block: <c>Given</c>, <c>Snapshot</c>, <c>Unchanged</c> and <c>Promise</c>.</summary>
/// <remarks>Apps import it with <c>using static</c>, so a block reads <c>Promise("...", condition)</c>.</remarks>
public static class PromiseStatements
{
    private static readonly MethodInfo MemberwiseCloneMethod =
        typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static readonly AsyncLocal<Action<string>?> KeptObserver = new();

    /// <summary>States what an operation guarantees at this point of a <c>When</c> block.</summary>
    /// <param name="name">The promise as a sentence, such as <c>"paying again changes nothing"</c>.</param>
    /// <param name="holds"><see langword="true"/> if the promise is kept; otherwise, <see langword="false"/>.</param>
    /// <exception cref="BrokenPromiseException"><paramref name="holds"/> is <see langword="false"/>.</exception>
    public static void Promise(string name, bool holds)
    {
        if (!holds)
            throw new BrokenPromiseException(name);

        KeptObserver.Value?.Invoke(name);
    }

    /// <summary>Calls a callback with the name of each promise kept from now on, in this flow of execution.</summary>
    /// <param name="onKept">The callback, given the promise's name each time <see cref="Promise"/> holds.</param>
    /// <returns>A scope that stops the calls when it's disposed.</returns>
    /// <remarks>
    /// The promise checker uses it to find a promise that no generated input reached. The callback can run on several
    /// threads at once.
    /// </remarks>
    public static IDisposable ObserveKeptPromises(Action<string> onKept)
    {
        Action<string>? previous = KeptObserver.Value;
        KeptObserver.Value = onKept;

        return new ObserverScope(previous);
    }

    /// <summary>Limits a <c>When</c> block to the inputs it describes.</summary>
    /// <param name="name">What the inputs are, such as <c>"it is open"</c>.</param>
    /// <param name="holds"><see langword="true"/> if the inputs are ones the block covers; otherwise, <see langword="false"/>.</param>
    /// <exception cref="InputNotCoveredException"><paramref name="holds"/> is <see langword="false"/>: the checker skips these inputs.</exception>
    public static void Given(string name, bool holds)
    {
        if (!holds)
            throw new InputNotCoveredException(name);
    }

    /// <summary>Returns a copy of a value as it is now, to compare against after an operation.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value to copy.</param>
    /// <returns>A shallow copy: its members hold the same values, and collections are shared, not copied.</returns>
    /// <remarks>An operation that replaces a collection, rather than changing it in place, shows up as a change.</remarks>
    public static T Snapshot<T>(T value) where T : class => (T)MemberwiseCloneMethod.Invoke(value, null)!;

    /// <summary>Returns whether every public property of a value still equals its snapshot.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value after the operation.</param>
    /// <param name="snapshot">The value before it, from <see cref="Snapshot{T}"/>.</param>
    /// <returns><see langword="true"/> if nothing about the value changed; otherwise, <see langword="false"/>.</returns>
    public static bool Unchanged<T>(T value, T snapshot) where T : class =>
        typeof(T)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.GetIndexParameters().Length == 0)
            .All(property => Equals(property.GetValue(value), property.GetValue(snapshot)));

    private sealed class ObserverScope(Action<string>? previous) : IDisposable
    {
        public void Dispose() => KeptObserver.Value = previous;
    }
}

/// <summary>Represents a promise that an operation didn't keep.</summary>
/// <param name="promise">The promise as a sentence.</param>
public sealed class BrokenPromiseException(string promise) : Exception($"The promise \"{promise}\" was broken.")
{
    /// <summary>Gets the promise that was broken.</summary>
    public string Promise { get; } = promise;
}

/// <summary>Represents inputs a <c>When</c> block doesn't cover, which the checker skips.</summary>
/// <param name="given">The condition the inputs didn't meet.</param>
public sealed class InputNotCoveredException(string given) : Exception($"The inputs aren't covered: \"{given}\" is false.")
{
    /// <summary>Gets the condition the inputs didn't meet.</summary>
    public string Given { get; } = given;
}
