namespace VerticalSlice.Kernel;

/// <summary>
/// An error from a step, with the answers to give instead for some of its error types. Start one with
/// <c>Replace</c> on an <c>Errors&lt;...&gt;</c>, then end it with <see cref="PassOn{TOutcome}"/>.
/// </summary>
/// <example>
/// <code>
/// if (saveError is { } failed)
///     return failed
///         .Replace((PersistenceErrors.Changed changed) => new TodoErrors.NotFound(request.Id))
///         .PassOn&lt;TodoDeleteOutcome&gt;();
/// </code>
/// </example>
/// <remarks>
/// Analyzer rule ET0015 checks the whole expression at build time: the outcome must list every error that isn't
/// replaced and every answer, so <see cref="PassOn{TOutcome}"/> can't fail at run time. Write the replacements and
/// <see cref="PassOn{TOutcome}"/> as one expression, so the rule can see them.
/// </remarks>
public readonly struct ErrorReplacements
{
    private readonly Error _error;
    private readonly object? _answer;

    /// <summary>Initializes a new instance of the <see cref="ErrorReplacements"/> struct, with no replacement yet.</summary>
    /// <param name="error">The step's error.</param>
    public ErrorReplacements(Error error)
        : this(error, answer: null)
    {
    }

    private ErrorReplacements(Error error, object? answer)
    {
        ArgumentNullException.ThrowIfNull(error);

        _error = error;
        _answer = answer;
    }

    /// <summary>Returns these replacements with one more: an answer to give when the error is of a given type.</summary>
    /// <typeparam name="TReplaced">The error to answer differently, or a kind it derives from.</typeparam>
    /// <typeparam name="TAnswer">The answer: one of the caller's errors, or its success value.</typeparam>
    /// <param name="replace">
    /// A function that returns the answer for that error, such as
    /// <c>(PersistenceErrors.Changed changed) =&gt; new TodoErrors.NotFound(request.Id)</c>. It runs only when the
    /// error is a <typeparamref name="TReplaced"/> and no earlier replacement matched.
    /// </param>
    public ErrorReplacements Replace<TReplaced, TAnswer>(Func<TReplaced, TAnswer> replace)
        where TReplaced : Error
        where TAnswer : notnull
    {
        ArgumentNullException.ThrowIfNull(replace);

        return _answer is null && _error is TReplaced replaced
            ? new ErrorReplacements(_error, replace(replaced))
            : this;
    }

    /// <summary>Returns the replacement's answer as the caller's outcome, or the error unchanged when none matched.</summary>
    /// <typeparam name="TOutcome">The caller's outcome, such as <c>TodoDeleteOutcome</c>.</typeparam>
    public TOutcome PassOn<TOutcome>()
        where TOutcome : IOutcomeFactory<TOutcome>
    {
        object result = _answer ?? _error ?? throw OutcomeGuard.Uninitialized();

        if (result is not Error error)
            return TOutcome.FromSuccess(result);

        return TOutcome.TryFromError(error, out TOutcome outcome)
            ? outcome
            : throw new System.Diagnostics.UnreachableException(
                $"{typeof(TOutcome).Name} doesn't list {error.GetType().Name}; ET0015 reports this at build time.");
    }
}
