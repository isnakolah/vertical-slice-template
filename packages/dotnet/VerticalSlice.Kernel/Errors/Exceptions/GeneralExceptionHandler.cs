using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Kernel;

/// <summary>Logs any exception without its own handler and answers with <see cref="ServerErrors.Unexpected"/>.</summary>
/// <param name="logger">The logger.</param>
public sealed class GeneralExceptionHandler(
        ILogger<GeneralExceptionHandler> logger
    ) : IExceptionHandler<Exception>
{
    /// <inheritdoc/>
    public ValueTask<IResult> HandleAsync(Exception exception)
    {
        logger.LogError(exception, "Unhandled exception occurred.");

        // The same shape as every other error, and nothing about the cause.
        return ValueTask.FromResult<IResult>(new ServerErrors.Unexpected().ToProblem());
    }
}
