namespace VerticalSlice.Kernel;

/// <summary>
/// The last net: a fault no adapter turned into a value (a bug, an outage nothing anticipated) is answered by its
/// exception handler, ending at <see cref="ServerErrors.Unexpected"/>, so even a fault has the problem shape.
/// </summary>
/// <param name="serviceProvider">Where the <see cref="IExceptionHandler{TException}"/> for what was thrown is found.</param>
[ErrorAdapter]
public sealed class ExceptionHandlingFilter(
        IServiceProvider serviceProvider
    ) : IEndpointFilter
{
    /// <inheritdoc/>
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
            Type handlerType = typeof(IExceptionHandler<>).MakeGenericType(ex.GetType());

            dynamic? handler = serviceProvider.GetService(handlerType) as dynamic 
                          ?? serviceProvider.GetService(typeof(IExceptionHandler<>).MakeGenericType(typeof(Exception)));

            return await handler?.HandleAsync((dynamic) ex)!;
        }
    }
}