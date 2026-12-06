using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Kernel;

public sealed class GeneralExceptionHandler(
        ILogger<GeneralExceptionHandler> logger
    ) : IExceptionHandler<Exception>
{
    public ValueTask<IResult> HandleAsync(Exception exception)
    {
        logger.LogError(exception, "Unhandled exception occurred.");

        // The same shape as every other error, and nothing about the cause.
        return ValueTask.FromResult<IResult>(new ServerErrors.Unexpected().ToProblem());
    }
}
