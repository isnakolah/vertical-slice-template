using FluentValidation.Results;

namespace VerticalSlice.Api;

public sealed class FluentValidationException()
    : Exception("One or more validation failures have occurred")
{
    public FluentValidationException(IEnumerable<ValidationFailure> failures) : this()
    {
        Errors = failures
            .GroupBy(e => e.PropertyName)
            .ToDictionary(
                group => group.Key, 
                group => group.Select(e => e.ErrorMessage).ToArray()
            );
    }

    public IDictionary<string, string[]> Errors { get; } = new Dictionary<string, string[]>();
}

public sealed class FluentValidationExceptionHandler 
    : IExceptionHandler<FluentValidationException>
{
    public ValueTask<IResult> HandleAsync(FluentValidationException exception)
    {
        var errors = exception.Errors
            .SelectMany(kvp => kvp.Value.Select(error => error))
            .ToList();

        var apiResponse = new ApiResponse<object>(
            data: null!,
            statusCode: StatusCodes.Status400BadRequest,
            success: false,
            message: "One or more validation errors occurred",
            errors: errors
        );

        return ValueTask.FromResult<IResult>(apiResponse);
    }
}