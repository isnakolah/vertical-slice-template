using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api;

public sealed class GeneralExceptionHandler(
        ILogger<GeneralExceptionHandler> logger
    ) : IExceptionHandler<Exception>
{
    public ValueTask<IResult> HandleAsync(Exception exception)
    {
        logger.LogError(exception, "Unhandled exception occurred.");

        return ValueTask.FromResult(Results.Problem(new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Internal Server Error",
            Detail = "An unexpected error occurred."
        }));
    }
}
