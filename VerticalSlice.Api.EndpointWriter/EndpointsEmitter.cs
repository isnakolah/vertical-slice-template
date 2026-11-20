using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;

namespace VerticalSlice.Api.Generator;

/// <summary>One file to write.</summary>
/// <param name="Feature">The feature it maps, or null for <see cref="EndpointsEmitter.MappingsFileName"/>.</param>
/// <param name="FeatureDirectory">The feature's <c>Features.*</c> folder, or null when none of its requests is in one.</param>
internal sealed record EmittedFile(string? Feature, string? FeatureDirectory, string FileName, string Source);

internal static class EndpointsEmitter
{
    /// <summary>The file that calls every feature's mappings. Written last: MSBuild uses it as the build stamp.</summary>
    public const string MappingsFileName = "EndpointMappings.cs";

    /// <summary>Marks a file as the writer's: it rewrites or deletes these, and never touches any other file.</summary>
    private const string Marker = "// Written by VerticalSlice.Api.EndpointWriter";

    private const string FeaturesFolderPrefix = "Features.";

    // Always imported, so the endpoint code reads as it would by hand.
    private static readonly string[] BaseUsings = ["Microsoft.AspNetCore.Builder", "Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Mvc"];

    private static readonly string[] VerbOrder = ["Get", "Post", "Put", "Delete"];

    public static bool IsWrittenByEndpointWriter(string source) =>
        source.AsSpan(0, Math.Min(source.Length, 200)).Contains(Marker.AsSpan(), StringComparison.Ordinal);

    /// <summary>Returns one file per feature, followed by the file that maps them all.</summary>
    public static IReadOnlyList<EmittedFile> Emit(TypeFacts[] types, Func<TypeFacts, ProducedResponse[]> responsesOf, Func<TypeFacts, string?> routeConstantOf, Func<TypeFacts, IReadOnlyList<string>> filtersOf, TypeNames names)
    {
        var features = types
            .Where(t => t is { Route: not null, IsExported: true })
            .GroupBy(FeatureOf)
            .OrderBy(feature => feature.Key, StringComparer.Ordinal)
            .ToArray();

        var files = features
            .Select(feature => new EmittedFile(
                Feature: feature.Key,
                FeatureDirectory: feature.Select(FeatureDirectoryOf).FirstOrDefault(directory => directory is not null),
                FileName: $"{feature.Key}Endpoints.cs",
                Source: EmitFeature(feature.Key, feature, responsesOf, routeConstantOf, filtersOf, names)))
            .ToList();

        files.Add(new EmittedFile(null, null, MappingsFileName, EmitMappings(features.Select(feature => feature.Key))));

        return files;
    }

    private static string EmitMappings(IEnumerable<string> features)
    {
        var source = new StringBuilder();

        AppendHeader(source, BaseUsings);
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

    private static string EmitFeature(string feature, IEnumerable<TypeFacts> requests, Func<TypeFacts, ProducedResponse[]> responsesOf, Func<TypeFacts, string?> routeConstantOf, Func<TypeFacts, IReadOnlyList<string>> filtersOf, TypeNames names)
    {
        var body = new StringBuilder();

        body.AppendLine($$"""
            /// <summary>The {{feature}} endpoints, sorted by route.</summary>
            internal static class {{feature}}Endpoints
            {
                public static WebApplication Map{{feature}}Endpoints(this WebApplication app)
                {
                    // Shared by every endpoint below. ExceptionHandlingFilter is added here so it wraps each
                    // endpoint's own filters, and what they throw becomes a documented response.
                    var endpoints = app.MapGroup("")
                        .WithTags({{Literal(feature)}})
                        .WithOpenApi()
                        .AddEndpointFilter<ExceptionHandlingFilter>();

            """);

        var ordered = requests
            .OrderBy(request => request.Route!.Template, StringComparer.Ordinal)
            .ThenBy(request => Array.IndexOf(VerbOrder, request.Route!.Verb));

        foreach (var request in ordered)
            EmitEndpoint(body, request, responsesOf(request), routeConstantOf(request), filtersOf(request));

        body.AppendLine("""
                    return app;
                }
            }
            """);

        var (shortened, usings) = Shorten(body.ToString(), names);
        var source = new StringBuilder();

        AppendHeader(source, usings);
        source.Append(shortened);

        return source.ToString();
    }

    private static void EmitEndpoint(StringBuilder source, TypeFacts type, ProducedResponse[] responses, string? routeConstant, IReadOnlyList<string> filters)
    {
        var route = type.Route!;

        // Only reads stop when the client disconnects: stopping a command midway could leave partial data.
        var isRead = route.Verb == "Get";
        var token = isRead ? "cancellationToken" : "global::System.Threading.CancellationToken.None";

        var declaredResponse = type.Implementing(WellKnownNames.Request).First().FirstArgument;

        // The route is written as a literal, not the Routes constant it comes from: Rider's Endpoints window
        // only discovers literal routes. It's re-read from the constant on every build, so they can't drift.
        source.AppendLine($"        // {route.Verb.ToUpperInvariant()} {route.Template}{(routeConstant is null ? "" : $", from {routeConstant}")}");
        source.AppendLine($"        endpoints.Map{route.Verb}({Literal(route.Template)}, static (");
        source.AppendLine($"                [FromServices] global::VerticalSlice.Api.IRequestPipeline<{type.Display}, {declaredResponse}> pipeline,");
        source.AppendLine($"                [AsParameters] {type.Display} request{(isRead ? "," : ") =>")}");

        if (isRead)
            source.AppendLine("                global::System.Threading.CancellationToken cancellationToken) =>");

        source.AppendLine($"                pipeline.Send(request, {token}))");

        // What it is, who may call it, what wraps it, and what it returns.
        source.AppendLine($"            .WithName({Literal(type.Name)})");
        source.AppendLine($"            .WithSummary({Literal(route.Summary)})");
        source.AppendLine($"            .WithDescription({Literal(route.Description)})");

        if (type.RequiresAuthorization)
            source.AppendLine("            .RequireAuthorization()");

        if (type.IsPasswordRateLimited)
            source.AppendLine("            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName)");

        foreach (var filter in filters)
            source.AppendLine($"            .AddEndpointFilter<{filter}>()");

        foreach (var response in responses)
        {
            var produces = response switch
            {
                { IsProblem: true, BodyType: $"global::{WellKnownNames.HttpValidationProblemDetails}" } => "ProducesValidationProblem",
                { IsProblem: true } => "ProducesProblem",
                { BodyType: null } => "Produces",
                _ => $"Produces<{response.BodyType}>",
            };

            source.AppendLine($"            .{produces}({response.StatusConstant})");
        }

        // Ends the statement on the last call rather than a line of its own.
        source.Length -= Environment.NewLine.Length;
        source.AppendLine(";");
        source.AppendLine();
    }

    private static void AppendHeader(StringBuilder source, IEnumerable<string> usings)
    {
        source.AppendLine($$"""
            {{Marker}} before each build. Don't edit this file: change the
            // route attribute on the request type or what its handler returns instead.
            // No <auto-generated> tag: Rider leaves files with one out of its Endpoints window.
            #nullable enable
            #pragma warning disable CS0612, CS0618, ASPDEPR002

            """);

        foreach (var ns in usings.OrderBy(ns => ns, StringComparer.Ordinal))
            source.AppendLine($"using {ns};");

        source.AppendLine();
        source.AppendLine($"namespace {TypeNames.FileNamespace};");
        source.AppendLine();
    }

    private static readonly Regex QualifiedName = new(@"global::(?<path>[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)", RegexOptions.Compiled);

    /// <summary>
    /// Replaces each <c>global::</c>-qualified name with its short form when that still binds to the same
    /// type in this file, and returns the <c>using</c> directives the short names need. Anything that could
    /// be ambiguous stays fully qualified, so the output always compiles to the same thing.
    /// </summary>
    private static (string Source, IReadOnlyCollection<string> Usings) Shorten(string source, TypeNames names)
    {
        var found = QualifiedName.Matches(source)
            .Select(match => (Match: match, Parts: names.Split(match.Groups["path"].Value)))
            .Where(item => item.Parts is not null)
            .Select(item => (item.Match, Namespace: item.Parts!.Value.Namespace, TypePath: item.Parts.Value.TypePath))
            .ToArray();

        // Checked against every namespace that could be imported, so adding the ones actually needed
        // can't make a name that was judged unambiguous ambiguous.
        var candidates = found.Select(item => item.Namespace).Concat(BaseUsings).Distinct(StringComparer.Ordinal).ToArray();
        var usings = new SortedSet<string>(BaseUsings, StringComparer.Ordinal);
        var result = new StringBuilder(source);

        foreach (var (match, ns, typePath) in found.Reverse())
        {
            var typeName = typePath.Split('.')[0];
            var arity = typePath.Contains('.') ? 0 : ArityAt(source, match.Index + match.Length);

            if (!names.ResolvesTo(ns, typeName, arity, candidates))
                continue;

            result.Remove(match.Index, match.Length).Insert(match.Index, typePath);

            if (ns != TypeNames.FileNamespace && !names.GlobalUsings.Contains(ns))
                usings.Add(ns);
        }

        return (result.ToString(), usings);
    }

    // The number of type arguments in the <...> that starts at index, or 0 when there isn't one.
    private static int ArityAt(string source, int index)
    {
        if (index >= source.Length || source[index] != '<')
            return 0;

        var (depth, arity) = (0, 1);

        for (var i = index; i < source.Length; i++)
        {
            switch (source[i])
            {
                case '<': depth++; break;
                case '>' when --depth == 0: return arity;
                case ',' when depth == 1: arity++; break;
            }
        }

        return 0;
    }

    // The folder, not the namespace: a namespace feeds the stored feature keys, so one that doesn't
    // follow the folder (say, VerticalSlice.Api.Queries.SomeQuery) can't simply be corrected.
    private static string FeatureOf(TypeFacts type)
    {
        var directory = FeatureDirectoryOf(type);

        return directory is not null ? Path.GetFileName(directory)[FeaturesFolderPrefix.Length..] : NamespaceFeatureOf(type);
    }

    // The innermost Features.* folder holding the request, as a full path.
    private static string? FeatureDirectoryOf(TypeFacts type)
    {
        var segments = type.Location.FilePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var index = Array.FindLastIndex(segments, segment => segment.StartsWith(FeaturesFolderPrefix, StringComparison.Ordinal));

        return index < 0 ? null : string.Join(Path.DirectorySeparatorChar, segments[..(index + 1)]);
    }

    // The second-to-last namespace segment: VerticalSlice.Api.Features.Auth.Commands gives "Auth".
    private static string NamespaceFeatureOf(TypeFacts type)
    {
        var parts = type.Namespace.Split('.');

        return parts.Length >= 2 ? parts[^2] : type.Namespace;
    }

    private static string Literal(string value) => SymbolDisplay.FormatLiteral(value, quote: true);
}
