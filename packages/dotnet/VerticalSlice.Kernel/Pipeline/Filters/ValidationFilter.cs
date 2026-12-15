namespace VerticalSlice.Kernel;

/// <summary>
/// Sends the 400 for a request that breaks its rules, before the feature gate and the handler. Applies to every
/// request that is <see cref="IValidatable"/> or holds a member that is, whether or not the endpoint asks for it.
/// </summary>
/// <remarks>Synchronous: a valid request costs one <see cref="Rules"/> and no task.</remarks>
/// <param name="clock">The time rules compare dates with: <see cref="Rules.Now"/>.</param>
[AppliesWhenValidated]
// No [FailsWith]: RequestErrors.Invalid is in the handler's own Outcome (ET0011), which documents it.
public sealed class ValidationFilter<TRequest>(
        IDateTimeService clock
    ) : IEndpointFilter
    where TRequest : class
{
    /// <inheritdoc/>
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ValidationErrors errors = Validation.Check(context.Request<TRequest>(), clock.UtcNow);

        return errors.IsValid
            ? next(context)
            : ValueTask.FromResult<object?>(new RequestErrors.Invalid(errors).ToProblem());
    }
}
