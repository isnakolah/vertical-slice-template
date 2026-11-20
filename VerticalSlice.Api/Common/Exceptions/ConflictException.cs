namespace VerticalSlice.Api;

/// <summary>
/// A 409 from a handler whose return type can't carry one, such as a create that returns <c>CreatedAtRoute</c>.
/// Where the handler returns an <see cref="ApiResponse{T}"/> or <see cref="IResult"/>, return <see cref="ApiResult.Conflict{TResponse}(ValidationErrors, string)"/> instead.
/// </summary>
public sealed class ConflictException(ValidationErrors errors)
    : Exception($"The request conflicts with existing data: {errors}")
{
    public ValidationErrors Errors { get; } = errors;
}

public sealed class ConflictExceptionHandler
    : IExceptionHandler<ConflictException>
{
    public ValueTask<IResult> HandleAsync(ConflictException exception) =>
        ValueTask.FromResult<IResult>(ApiResult.Conflict<object>(exception.Errors));
}
