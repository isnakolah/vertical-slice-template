using MediatR.Pipeline;

namespace VerticalSlice.Api;

public sealed class ValidationBehaviour<TRequest>(
        IEnumerable<IValidator<TRequest>> validators
    ) : IRequestPreProcessor<TRequest> 
    where TRequest : IBaseRequest
{
    public async Task Process(TRequest request, CancellationToken cancellationToken)
    {
        if (!validators.Any())
            return;

        var context = new ValidationContext<TRequest>(request);

        var validationResults = await Task.WhenAll(
            validators.Select(v => v.ValidateAsync(context, cancellationToken)));

        var failures = validationResults
            .SelectMany(result => result.Errors.Where(failure => failure != null))
            .ToArray();

        if (failures.Length != 0)
            throw new FluentValidationException(failures);
    }
}
