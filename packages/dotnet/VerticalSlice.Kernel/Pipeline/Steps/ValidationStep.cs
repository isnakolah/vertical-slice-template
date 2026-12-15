namespace VerticalSlice.Kernel;

/// <summary>
/// Validates requests sent in-process, by one handler to another or from an event handler, which no endpoint
/// filter sees. Over HTTP, <see cref="ValidationFilter{TRequest}"/> has already sent the 400, so this passes.
/// A broken request is answered with <see cref="RequestErrors.Invalid"/>, which every validated request's outcome
/// lists (ET0011), so the sender handles it like any other error.
/// </summary>
/// <param name="clock">The time rules compare dates with: <see cref="Rules.Now"/>.</param>
[AppliesWhenValidated]
public sealed class ValidationStep<TRequest, TResponse>(
        IDateTimeService clock
    ) : IPipelineStep<TRequest, TResponse>
    where TRequest : class
    where TResponse : IOutcomeFactory<TResponse>
{
    /// <inheritdoc/>
    public Task<TResponse> HandleAsync(TRequest request, Func<CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken)
    {
        ValidationErrors errors = Validation.Check(request, clock.UtcNow);

        if (errors.IsValid)
            return next(cancellationToken);

        // ET0011 makes every validated request's outcome list RequestErrors.Invalid, so this can't fail.
        return OutcomeFailure.TryCreate(new RequestErrors.Invalid(errors), out TResponse invalid)
            ? Task.FromResult(invalid)
            : throw new System.Diagnostics.UnreachableException($"{typeof(TResponse)} doesn't list RequestErrors.Invalid, which ET0011 requires.");
    }
}
