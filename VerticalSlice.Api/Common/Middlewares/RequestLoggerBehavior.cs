using MediatR.Pipeline;

namespace VerticalSlice.Api;

public sealed class RequestLoggerBehavior<TRequest>(
        ILogger<TRequest> logger
    ) : IRequestPreProcessor<TRequest> 
    where TRequest: IBaseRequest
{
    public Task Process(TRequest request, CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        
        logger.LogInformation("Request: {Name}", requestName);

        return Task.CompletedTask;
    }
}
