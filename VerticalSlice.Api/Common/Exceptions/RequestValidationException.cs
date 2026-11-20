namespace VerticalSlice.Api;

/// <summary>A request sent in-process broke its rules. Inside an HTTP request it becomes the same 400 the endpoint sends.</summary>
public sealed class RequestValidationException(Type request, ValidationErrors errors)
    : Exception($"{request.Name} is invalid: {errors}")
{
    public ValidationErrors Errors { get; } = errors;
}

public sealed class RequestValidationExceptionHandler
    : IExceptionHandler<RequestValidationException>
{
    public ValueTask<IResult> HandleAsync(RequestValidationException exception) =>
        ValueTask.FromResult<IResult>(ApiResult.ValidationFailed(exception.Errors));
}
