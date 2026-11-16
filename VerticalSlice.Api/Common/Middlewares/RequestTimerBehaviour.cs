using System.Diagnostics; 

namespace VerticalSlice.Api;

public class RequestTimerBehaviour<TRequest, TResponse>(
    ILogger<RequestTimerBehaviour<TRequest, TResponse>> logger
    ) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IBaseRequest
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var response = await next();
        stopwatch.Stop();
        
        logger.LogInformation(
            "Handled {RequestName} in {ElapsedMilliseconds} ms.",
            typeof(TRequest).Name,
            stopwatch.Elapsed.TotalMilliseconds);

        return response;
    }
}