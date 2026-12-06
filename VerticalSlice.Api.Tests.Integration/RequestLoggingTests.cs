using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Serilog.Events;
using Serilog.Extensions.Hosting;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>What the one Serilog event per request says about which request it was.</summary>
public class RequestLoggingTests
{
    [Fact(DisplayName = "Request log: a request an endpoint matched carries its request name")]
    public void MatchedEndpoint_AddsRequestName()
    {
        DefaultHttpContext http = new();
        http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new EndpointNameMetadata("TodoGetByIdQuery")), "GET todos/{id}"));

        PropertiesFor(http).Should().ContainSingle(property => property.Name == "RequestName")
            .Which.Value.Should().BeEquivalentTo(new ScalarValue("TodoGetByIdQuery"));
    }

    [Fact(DisplayName = "Request log: a request no endpoint matched has no request name")]
    public void NoEndpoint_AddsNothing()
    {
        PropertiesFor(new DefaultHttpContext()).Should().BeEmpty();
    }

    private static LogEventProperty[] PropertiesFor(HttpContext http)
    {
        // A real logger, because the context binds each property through it, and the default silent logger binds none.
        DiagnosticContext diagnosticContext = new(new Serilog.LoggerConfiguration().CreateLogger());
        using DiagnosticContextCollector collector = diagnosticContext.BeginCollection();

        RequestLogging.Enrich(diagnosticContext, http);

        collector.TryComplete(out IEnumerable<LogEventProperty>? properties, out _).Should().BeTrue();

        return properties!.ToArray();
    }
}
