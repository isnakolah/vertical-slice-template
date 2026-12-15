namespace VerticalSlice.Kernel;

/// <summary>
/// Logs the specific failure behind a 500. The client only ever gets <see cref="ServerErrors.Unexpected"/>, with a
/// <c>traceId</c>: this is the line that ID leads to, with the error's own code and what was thrown.
/// </summary>
/// <param name="logger">The logger.</param>
public sealed class ServerErrorLoggingStep<TRequest, TResponse>(
        ILogger<TRequest> logger
    ) : IPipelineStep<TRequest, TResponse>
    where TRequest : notnull
{
    /// <inheritdoc/>
    public async Task<TResponse> HandleAsync(TRequest request, Func<CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken)
    {
        TResponse response = await next(cancellationToken);

        if (response is IOutcome outcome && outcome.Failure() is UnexpectedError error)
            logger.LogError(error.Cause, "{RequestName} failed with {ErrorCode}: {ErrorDetail}", typeof(TRequest).Name, error.Code, error.Detail);

        return response;
    }
}
