namespace VerticalSlice.Api;

public sealed class ExceptionHandlingFilter(
        IServiceProvider serviceProvider
    ) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            // The client has gone, so there's no one to send an error to.
            return Results.Empty;
        }
        catch (Exception ex)
        {
            var handlerType = typeof(IExceptionHandler<>).MakeGenericType(ex.GetType());

            var handler = serviceProvider.GetService(handlerType) as dynamic 
                          ?? serviceProvider.GetService(typeof(IExceptionHandler<>).MakeGenericType(typeof(Exception)));

            return await handler?.HandleAsync((dynamic) ex)!;
        }
    }
}