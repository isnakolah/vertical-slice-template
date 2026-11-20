using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace VerticalSlice.Api.Generator;

internal static class EndpointsEmitter
{
    /// <summary>The file that calls every feature's mappings. Written last: MSBuild uses it as the build stamp.</summary>
    public const string MappingsFileName = "EndpointMappings.cs";

    private const string Header = """
        // Written by VerticalSlice.Api.EndpointWriter before each build. Don't edit this file: change the
        // route attribute on the request type or what its handler returns instead.
        #nullable enable
        #pragma warning disable CS0612, CS0618, ASPDEPR002

        using Microsoft.AspNetCore.Builder;
        using Microsoft.AspNetCore.Http;
        using Microsoft.AspNetCore.Mvc;

        namespace VerticalSlice.Api;
        """;

    /// <summary>Returns one file per feature, followed by the file that maps them all.</summary>
    public static IReadOnlyList<(string FileName, string Source)> Emit(TypeFacts[] types, Func<TypeFacts, ProducedResponse[]> responsesOf, Func<TypeFacts, string?> routeConstantOf, Func<TypeFacts, IReadOnlyList<string>> filtersOf)
    {
        var features = types
            .Where(t => t is { Route: not null, IsExported: true })
            .GroupBy(FeatureOf)
            .OrderBy(feature => feature.Key, StringComparer.Ordinal)
            .ToArray();

        var files = features
            .Select(feature => ($"{feature.Key}Endpoints.cs", EmitFeature(feature.Key, feature, responsesOf, routeConstantOf, filtersOf)))
            .ToList();

        files.Add((MappingsFileName, EmitMappings(features.Select(feature => feature.Key))));

        return files;
    }

    private static string EmitMappings(IEnumerable<string> features)
    {
        var source = new StringBuilder();

        source.AppendLine(Header);
        source.AppendLine("""

            /// <summary>Maps every request type marked with a route attribute to its endpoint.</summary>
            public static class GeneratedEndpointMappings
            {
                public static WebApplication MapEndpoints(this WebApplication app)
                {
            """);

        foreach (var feature in features)
            source.AppendLine($"        app.Map{feature}Endpoints();");

        source.AppendLine("""

                    return app;
                }
            }
            """);

        return source.ToString();
    }

    private static string EmitFeature(string feature, IEnumerable<TypeFacts> requests, Func<TypeFacts, ProducedResponse[]> responsesOf, Func<TypeFacts, string?> routeConstantOf, Func<TypeFacts, IReadOnlyList<string>> filtersOf)
    {
        var source = new StringBuilder();

        source.AppendLine(Header);
        source.AppendLine($$"""

            internal static class {{feature}}Endpoints
            {
                public static WebApplication Map{{feature}}Endpoints(this WebApplication app)
                {
            """);

        foreach (var request in requests)
            EmitEndpoint(source, request, feature, responsesOf(request), routeConstantOf(request), filtersOf(request));

        source.AppendLine("""
                    return app;
                }
            }
            """);

        return source.ToString();
    }

    private static void EmitEndpoint(StringBuilder source, TypeFacts type, string feature, ProducedResponse[] responses, string? routeConstant, IReadOnlyList<string> filters)
    {
        var route = type.Route!;

        // Only reads stop when the client disconnects: stopping a command midway could leave partial data.
        var (tokenParameter, tokenArgument) = route.Verb == "Get"
            ? (", global::System.Threading.CancellationToken cancellationToken", "cancellationToken")
            : (string.Empty, "global::System.Threading.CancellationToken.None");

        var declaredResponse = type.Implementing(WellKnownNames.Request).First().FirstArgument;
        var pipeline = $"global::VerticalSlice.Api.IRequestPipeline<{type.Display}, {declaredResponse}>";

        source.AppendLine($"        app.Map{route.Verb}({routeConstant ?? Literal(route.Template)}, static ([FromServices] {pipeline} pipeline, [AsParameters] {type.Display} request{tokenParameter}) => pipeline.Send(request, {tokenArgument}))");

        foreach (var response in responses)
        {
            var produces = response switch
            {
                { IsProblem: true } => "ProducesProblem",
                { BodyType: null } => "Produces",
                _ => $"Produces<{response.BodyType}>",
            };

            source.AppendLine($"            .{produces}({response.StatusConstant})");
        }

        source.AppendLine($"            .WithName({Literal(type.Name)})");
        source.AppendLine($"            .WithTags({Literal(feature)})");
        source.AppendLine($"            .WithSummary({Literal(route.Summary)})");
        source.AppendLine($"            .WithDescription({Literal(route.Description)})");
        source.AppendLine("            .WithOpenApi()");
        source.Append("            .AddEndpointFilter<ExceptionHandlingFilter>()");

        // Inside the exception filter, so what they throw becomes the documented responses.
        foreach (var filter in filters)
        {
            source.AppendLine();
            source.Append($"            .AddEndpointFilter<{filter}>()");
        }

        if (type.IsPasswordRateLimited)
        {
            source.AppendLine();
            source.Append("            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName)");
        }

        if (type.RequiresAuthorization)
        {
            source.AppendLine();
            source.Append("            .RequireAuthorization()");
        }

        source.AppendLine(";");
        source.AppendLine();
    }

    // The folder, not the namespace: a namespace feeds the stored feature keys, so one that doesn't
    // follow the folder (say, VerticalSlice.Api.Queries.SomeQuery) can't simply be corrected.
    private static string FeatureOf(TypeFacts type)
    {
        const string prefix = "Features.";

        var folder = type.Location.FilePath
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .LastOrDefault(segment => segment.StartsWith(prefix, StringComparison.Ordinal));

        return folder is not null ? folder[prefix.Length..] : NamespaceFeatureOf(type);
    }

    // The second-to-last namespace segment: VerticalSlice.Api.Features.Auth.Commands gives "Auth".
    private static string NamespaceFeatureOf(TypeFacts type)
    {
        var parts = type.Namespace.Split('.');

        return parts.Length >= 2 ? parts[^2] : type.Namespace;
    }

    private static string Literal(string value) => SymbolDisplay.FormatLiteral(value, quote: true);
}
