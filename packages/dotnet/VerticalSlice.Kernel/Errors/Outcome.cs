namespace VerticalSlice.Kernel;

// An Outcome is the success value OR one of the specific errors an operation declares:
//
//     Outcome<Todo, TodoErrors.NotFound>
//
// It deconstructs Go-style, and the error half keeps its closed set of cases:
//
//     var (todo, error) = await query.FirstOrErrorAsync(...);   // error : TodoErrors.NotFound? (Errors<...>? for 2+)
//     if (error is TodoErrors.NotFound) return error;   // for 2+: failed.PassOn<...>(), after a Replace for each one answered differently
//     todo.Title ...                                // no `!`
//
// Like Go, `todo` is typed as present and holds default when `error` is set. The compiler can't link two out
// values, so analyzer rule ET0006 does: the statement right after the deconstruction must check the error (a null
// check, or a type check that covers every error it can hold) and leave (return/throw).
// TryGetValue(out T value, out TError? error) is the alternative for expressions.
//
// Outcome<T, TError1..N> and Errors<TError1..N> are generated for N = 1..12 by VerticalSlice.Generator
// (OutcomeArities). This file holds what every arity shares. default(Outcome<...>) holds no case at all
// (unions are structs), so deconstructing it throws instead of pretending to be a success.

/// <summary>Non-generic view of any outcome, for code that only needs to know whether it failed.</summary>
public interface IOutcome
{
    /// <summary>Gets the case the outcome holds: the success value or an <see cref="Error"/>.</summary>
    object? Value { get; }
}

/// <summary>View of any outcome whose success value is <typeparamref name="T"/>, whatever its error list.</summary>
/// <typeparam name="T">The success value type.</typeparam>
public interface IOutcome<out T> : IOutcome
    where T : notnull;

/// <summary>
/// Builds an outcome where its type is only known generically, as a pipeline step's <c>TResponse</c>: constrain the
/// type parameter to this and call its members on it. Every generated <c>Outcome&lt;...&gt;</c> implements it, explicitly,
/// so the members aren't part of an outcome's own surface. Compiled per outcome: no reflection.
/// </summary>
/// <typeparam name="TSelf">The outcome type itself.</typeparam>
public interface IOutcomeFactory<TSelf> : IOutcome
    where TSelf : IOutcomeFactory<TSelf>
{
    /// <summary>The outcome holding <paramref name="error"/>, when the outcome lists the error's type; otherwise false.</summary>
    /// <param name="error">The error.</param>
    /// <param name="outcome">When this method returns <see langword="true"/>, the failed outcome.</param>
    static abstract bool TryFromError(Error error, out TSelf outcome);

    /// <summary>The success value's type, to read one back from storage.</summary>
    static abstract Type SuccessType { get; }

    /// <summary>The outcome holding <paramref name="value"/>, which must be a <see cref="SuccessType"/>.</summary>
    /// <param name="value">The success value. One of any other type throws.</param>
    static abstract TSelf FromSuccess(object value);
}

/// <summary>Extension methods for reading any outcome.</summary>
public static class OutcomeExtensions
{
    extension(IOutcome outcome)
    {
        /// <summary>Gets the error, or <see langword="null"/> on success.</summary>
        public Error? Failure()
        {
            ArgumentNullException.ThrowIfNull(outcome);

            return outcome.Value switch
            {
                Error error => error,
                null => throw OutcomeGuard.Uninitialized(),
                _ => null,
            };
        }
    }

    extension<T>(IOutcome<T> outcome)
        where T : notnull
    {
        /// <summary>Converts the outcome to a single value.</summary>
        /// <param name="onSuccess">A function to convert the success value.</param>
        /// <param name="onFailure">A function to convert the error.</param>
        public TOut Match<TOut>(Func<T, TOut> onSuccess, Func<Error, TOut> onFailure)
        {
            ArgumentNullException.ThrowIfNull(outcome);
            ArgumentNullException.ThrowIfNull(onSuccess);
            ArgumentNullException.ThrowIfNull(onFailure);

            return outcome.Value switch
            {
                Error error => onFailure(error),
                T value => onSuccess(value),
                _ => throw OutcomeGuard.Uninitialized(),
            };
        }
    }
}

/// <summary>Used by the generated unions, for an outcome that was never assigned.</summary>
internal static class OutcomeGuard
{
    public static InvalidOperationException Uninitialized() =>
        new("The outcome is uninitialized: default(Outcome<...>) is neither a success nor an error.");
}
