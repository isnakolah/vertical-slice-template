using System.Diagnostics;

namespace VerticalSlice.Api;

public sealed class RequestLoggingFilter<TRequest>(
        ILogger<TRequest> logger
    ) : IEndpointFilter
    where TRequest : notnull
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        string requestName = typeof(TRequest).Name;

        logger.LogInformation("Request: {Name}", requestName);

        long started = Stopwatch.GetTimestamp();
        object? result = await next(context);

        logger.LogInformation(
            "Handled {RequestName} in {ElapsedMilliseconds} ms.",
            requestName,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds);

        return result;
    }
}
