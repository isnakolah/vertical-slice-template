namespace VerticalSlice.Kernel;

/// <summary>For writing an endpoint filter: reaches the request it runs for.</summary>
public static class EndpointFilterContextExtensions
{
    extension(EndpointFilterInvocationContext context)
    {
        /// <summary>The <c>[AsParameters]</c> request the endpoint was called with.</summary>
        public TRequest Request<TRequest>() =>
            context.Arguments.OfType<TRequest>().FirstOrDefault()
            ?? throw new InvalidOperationException($"The endpoint has no {typeof(TRequest).Name} argument, so the filter can't run.");
    }
}
