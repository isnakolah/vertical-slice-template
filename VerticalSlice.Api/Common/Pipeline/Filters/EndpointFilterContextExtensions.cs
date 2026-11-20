namespace VerticalSlice.Api;

internal static class EndpointFilterContextExtensions
{
    /// <summary>The <c>[AsParameters]</c> request the endpoint was called with.</summary>
    public static TRequest Request<TRequest>(this EndpointFilterInvocationContext context) =>
        context.Arguments.OfType<TRequest>().FirstOrDefault()
        ?? throw new InvalidOperationException($"The endpoint has no {typeof(TRequest).Name} argument, so the filter can't run.");
}
