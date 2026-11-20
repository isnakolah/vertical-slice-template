namespace VerticalSlice.Api;

/// <summary>Runs FluentValidation validators, for slices not yet moved to <see cref="IValidatable"/>. Remove once none are left.</summary>
[AppliesWhenImplemented(typeof(IValidator<>))]
public sealed class FluentValidationFilter<TRequest>(
        IEnumerable<IValidator<TRequest>> validators
    ) : IEndpointFilter
    where TRequest : notnull
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var validationContext = new ValidationContext<TRequest>(context.Request<TRequest>());

        var validationResults = await Task.WhenAll(
            validators.Select(v => v.ValidateAsync(validationContext, context.HttpContext.RequestAborted)));

        var failures = validationResults
            .SelectMany(result => result.Errors.Where(failure => failure != null))
            .ToArray();

        if (failures.Length != 0)
            throw new FluentValidationException(failures);

        return await next(context);
    }
}
