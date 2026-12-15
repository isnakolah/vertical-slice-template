using Serilog;

namespace VerticalSlice.Api;

/// <summary>What the Serilog request log (<c>UseSerilogRequestLogging</c>) adds to its one event per request.</summary>
public static class RequestLogging
{
    /// <summary>
    /// Adds <c>RequestName</c>: the request type the endpoint maps, which the endpoint writer sets as the endpoint's
    /// name (its operation ID). A request no endpoint matched, such as an unknown route, has none, and neither has a
    /// 500, because the exception handler clears the endpoint before it answers.
    /// </summary>
    /// <param name="diagnosticContext">The request's log event: what's set on it is added to that one line.</param>
    /// <param name="httpContext">The request, once it's been answered.</param>
    public static void Enrich(IDiagnosticContext diagnosticContext, HttpContext httpContext)
    {
        if (httpContext.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>() is { } name)
            diagnosticContext.Set("RequestName", name.EndpointName);
    }
}
