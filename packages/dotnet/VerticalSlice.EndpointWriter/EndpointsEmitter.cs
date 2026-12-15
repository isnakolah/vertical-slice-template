using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;

namespace VerticalSlice.Generator;

/// <summary>One file to write.</summary>
/// <param name="Feature">The feature it maps, or null for <see cref="EndpointsEmitter.MappingsFileName"/>.</param>
/// <param name="FeatureDirectory">The feature's <c>Features.*</c> folder, or null when none of its requests is in one.</param>
internal sealed record EmittedFile(string? Feature, string? FeatureDirectory, string FileName, string Source);

internal static class EndpointsEmitter
{
    /// <summary>The file that calls every feature's mappings. Written last: MSBuild uses it as the build stamp.</summary>
    public const string MappingsFileName = "EndpointMappings.cs";

    /// <summary>Marks a file as the writer's: it rewrites or deletes these, and never touches any other file.</summary>
    private const string Marker = "// Written by VerticalSlice.EndpointWriter";

    private const string FeaturesFolderPrefix = "Features.";

    // Always imported, so the endpoint code reads as it would by hand.
    private static readonly string[] BaseUsings = ["Microsoft.AspNetCore.Builder", "Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Mvc"];

    private static readonly string[] VerbOrder = ["Get", "Post", "Put", "Patch", "Delete"];

    public static bool IsWrittenByEndpointWriter(string source) =>
        source.AsSpan(0, Math.Min(source.Length, 200)).Contains(Marker.AsSpan(), StringComparison.Ordinal);

    /// <summary>Returns one file per feature, followed by the file that maps them all.</summary>
    /// <param name="docsOf">What a request's OpenAPI operation says, from its doc comment or its route attribute.</param>
    /// <param name="outcomeOf">The <c>Outcome&lt;...&gt;</c> a request's handler declares, or null when the request declares its own response.</param>
    public static IReadOnlyList<EmittedFile> Emit(TypeFacts[] types, Func<TypeFacts, EndpointDocs> docsOf, Func<TypeFacts, ProducedResponse[]> responsesOf, Func<TypeFacts, HandlerOutcome?> outcomeOf, Func<TypeFacts, string?> routeConstantOf, Func<TypeFacts, IReadOnlyList<string>> filtersOf, Func<TypeFacts, IReadOnlyList<string>> filterErrorsOf, TypeNames names)
    {
        IGrouping<string, TypeFacts>[] features = types
            .Where(t => t is { Route: not null, IsExported: true })
            .GroupBy(FeatureOf)
            .OrderBy(feature => feature.Key, StringComparer.Ordinal)
            .ToArray();

        List<EmittedFile> files = features
            .Select(feature => new EmittedFile(
                Feature: feature.Key,
                FeatureDirectory: feature.Select(FeatureDirectoryOf).FirstOrDefault(directory => directory is not null),
                FileName: $"{feature.Key}Endpoints.cs",
                Source: EmitFeature(feature.Key, feature, docsOf, responsesOf, outcomeOf, routeConstantOf, filtersOf, filterErrorsOf, names)))
            .ToList();

        files.Add(new EmittedFile(null, null, MappingsFileName, EmitMappings(features.Select(feature => feature.Key))));

        return files;
    }

    private static string EmitMappings(IEnumerable<string> features)
    {
        StringBuilder source = new StringBuilder();

        AppendHeader(source, BaseUsings);
        source.AppendLine("""
            /// <summary>Maps every request type marked with a route attribute to its endpoint.</summary>
            public static class GeneratedEndpointMappings
            {
                extension(WebApplication app)
                {
                    public WebApplication MapEndpoints()
                    {
            """);

        foreach (string feature in features)
            source.AppendLine($"            app.Map{feature}Endpoints();");

        source.AppendLine("""

                        return app;
                    }
                }
            }
            """);

        return source.ToString();
    }

    private static string EmitFeature(string feature, IEnumerable<TypeFacts> requests, Func<TypeFacts, EndpointDocs> docsOf, Func<TypeFacts, ProducedResponse[]> responsesOf, Func<TypeFacts, HandlerOutcome?> outcomeOf, Func<TypeFacts, string?> routeConstantOf, Func<TypeFacts, IReadOnlyList<string>> filtersOf, Func<TypeFacts, IReadOnlyList<string>> filterErrorsOf, TypeNames names)
    {
        StringBuilder body = new StringBuilder();

        body.AppendLine($$"""
            /// <summary>The {{feature}} endpoints, sorted by route.</summary>
            internal static class {{feature}}Endpoints
            {
                public WebApplication Map{{feature}}Endpoints()
                {
                    // Shared by every endpoint below. ExceptionHandlingFilter is added here so it wraps each
                    // endpoint's own filters, and what they throw becomes a documented response.
                    RouteGroupBuilder endpoints = app.MapGroup("")
                        .WithTags({{Literal(feature)}})
                        .AddEndpointFilter<ExceptionHandlingFilter>();

            """);

        IOrderedEnumerable<TypeFacts> ordered = requests
            .OrderBy(request => request.Route!.Template, StringComparer.Ordinal)
            .ThenBy(request => Array.IndexOf(VerbOrder, request.Route!.Verb));

        foreach (TypeFacts? request in ordered)
            EmitEndpoint(body, request, docsOf(request), responsesOf(request), outcomeOf(request), routeConstantOf(request), filtersOf(request), filterErrorsOf(request));

        body.AppendLine("""
                    return app;
                }
            }
            """);

        (string? shortened, IReadOnlyCollection<string>? usings) = Shorten(InExtensionBlock(body.ToString(), "WebApplication app"), names);
        StringBuilder source = new StringBuilder();

        AppendHeader(source, usings);
        source.Append(shortened);

        return source.ToString();
    }

    // Moves a static class's members into a C# 14 extension block on the receiver, one level deeper:
    // `class C { members }` becomes `class C { extension(receiver) { members } }`.
    private static string InExtensionBlock(string staticClass, string receiver)
    {
        string[] lines = staticClass.TrimEnd('\n').Split('\n');
        int open = Array.IndexOf(lines, "{");
        int close = Array.LastIndexOf(lines, "}");
        StringBuilder result = new StringBuilder();

        foreach (string line in lines[..(open + 1)])
            result.Append(line).Append('\n');

        result.Append("    extension(").Append(receiver).Append(")\n    {\n");

        foreach (string line in lines[(open + 1)..close])
            result.Append(line.Length == 0 ? "" : "    " + line).Append('\n');

        result.Append("    }\n}\n");

        return result.ToString();
    }

    private static void EmitEndpoint(StringBuilder source, TypeFacts type, EndpointDocs docs, ProducedResponse[] responses, HandlerOutcome? outcome, string? routeConstant, IReadOnlyList<string> filters, IReadOnlyList<string> filterErrors)
    {
        RouteFacts route = type.Route!;

        // Only reads stop when the client disconnects: stopping a command midway could leave partial data.
        bool isRead = route.Verb == "Get";
        string token = isRead ? "cancellationToken" : "global::System.Threading.CancellationToken.None";

        // No handler declares an Outcome: ResponseAnalyzer has already reported it, so the build fails there.
        if (outcome is null)
            return;

        // The outcome comes from the handler's declaration, written out in full so the error list can be read here too.
        // On failure it's sent as its error's problem details; on success, bare, with the status the route calls for.
        string declaredResponse = outcome.Type;

        // The route is written as a literal, not the Routes constant it comes from: Rider's Endpoints window
        // only discovers literal routes. It's re-read from the constant on every build, so they can't drift.
        source.AppendLine($"        // {route.Verb.ToUpperInvariant()} {route.Template}{(routeConstant is null ? "" : $", from {routeConstant}")}");
        source.AppendLine($"        endpoints.Map{route.Verb}({Literal(route.Template)}, static async (");
        source.AppendLine($"                [FromServices] global::VerticalSlice.Kernel.IRequestPipeline<{type.Display}, {declaredResponse}> pipeline,");
        source.AppendLine($"                [AsParameters] {type.Display} request{(isRead ? "," : ") =>")}");

        if (isRead)
            source.AppendLine("                global::System.Threading.CancellationToken cancellationToken) =>");

        source.AppendLine($"                (await pipeline.SendAsync(request, {token})).ToHttpResult({SuccessResult(outcome, route)}))");

        // What it is, who may call it, what wraps it, and what it returns.
        source.AppendLine($"            .WithName({Literal(type.Name)})");
        source.AppendLine($"            .WithSummary({docs.Summary})");
        source.AppendLine($"            .WithDescription({docs.Description})");

        foreach (ParameterDocs parameter in docs.Parameters)
            source.AppendLine($"            .DescribesParameter({Literal(parameter.Name)}, {parameter.Description})");

        if (route.Verb == "Patch")
            source.AppendLine("            .AcceptsMergePatch()");

        if (type.RequiresAuthorization)
            source.AppendLine("            .RequireAuthorization()");

        if (type.IsPasswordRateLimited)
            source.AppendLine("            .RequireRateLimiting(global::VerticalSlice.Kernel.PasswordRateLimitedAttribute.PolicyName)");

        foreach (string filter in filters)
            source.AppendLine($"            .AddEndpointFilter<{filter}>()");

        // A 204 is documented by TypedResults.NoContent itself: Results<NoContent, ProblemHttpResult> adds its metadata,
        // so writing it here too would list the response twice.
        foreach (ProducedResponse response in responses.Where(response => response.Status != 204))
        {
            string produces = response switch
            {
                { IsProblem: true, BodyType: $"global::{WellKnownNames.HttpValidationProblemDetails}" } => "ProducesValidationProblem",
                { IsProblem: true } => "ProducesProblem",
                { BodyType: null } => "Produces",
                _ => $"Produces<{response.BodyType}>",
            };

            source.AppendLine($"            .{produces}({response.StatusConstant})");
        }

        // Each error's status, description and code, read at startup from the outcome's error list and the errors
        // its filters declare with [FailsWith].
        source.AppendLine($"            .ProducesErrors<{outcome.Type}>({string.Join(", ", filterErrors.Select(error => $"typeof({error})"))})");

        // Ends the statement on the last call rather than a line of its own.
        source.Length -= Environment.NewLine.Length;
        source.AppendLine(";");
        source.AppendLine();
    }

    // How a success is sent: 204 for Done, 201 with Location for a create, 200 otherwise. The location's {name}
    // placeholders become the success value's properties, so a misspelt one fails to compile in the generated file.
    private static string SuccessResult(HandlerOutcome outcome, RouteFacts route) => outcome.Success switch
    {
        SuccessKind.NoContent => "static _ => global::Microsoft.AspNetCore.Http.TypedResults.NoContent()",
        SuccessKind.Created => $"static value => global::VerticalSlice.Kernel.ApiResults.Created({LocationOf(route.Location!)}, value)",
        _ => "static value => global::VerticalSlice.Kernel.ApiResults.Ok(value)",
    };

    private static readonly Regex Placeholder = new(@"\{(?<name>[A-Za-z_]\w*)(?::[^}]*)?\}", RegexOptions.Compiled);

    // "api/v1/todos/{id}" becomes $"/api/v1/todos/{global::System.Uri.EscapeDataString(value.Id.ToString())}".
    private static string LocationOf(string template)
    {
        string path = "/" + template.TrimStart('/');
        string escaped = path.Replace("\\", "\\\\").Replace("\"", "\\\"");
        string interpolated = Placeholder.Replace(escaped, match =>
        {
            string name = match.Groups["name"].Value;
            string property = char.ToUpperInvariant(name[0]) + name[1..];

            return $"{{global::System.Uri.EscapeDataString(value.{property}.ToString()!)}}";
        });

        return "$\"" + interpolated + "\"";
    }

    private static void AppendHeader(StringBuilder source, IEnumerable<string> usings)
    {
        source.AppendLine($$"""
            {{Marker}} before each build. Don't edit this file: change the
            // request's doc comment or route attribute, or what its handler returns, instead.
            // No <auto-generated> tag: Rider leaves files with one out of its Endpoints window.
            #nullable enable
            #pragma warning disable CS0612, CS0618

            """);

        foreach (string? ns in usings.OrderBy(ns => ns, StringComparer.Ordinal))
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
        (Match Match, string Namespace, string TypePath)[] found = QualifiedName.Matches(source)
            .Select(match => (Match: match, Parts: names.Split(match.Groups["path"].Value)))
            .Where(item => item.Parts is not null)
            .Select(item => (item.Match, Namespace: item.Parts!.Value.Namespace, TypePath: item.Parts.Value.TypePath))
            .ToArray();

        // Checked against every namespace that could be imported, so adding the ones actually needed
        // can't make a name that was judged unambiguous ambiguous.
        string[] candidates = found.Select(item => item.Namespace).Concat(BaseUsings).Distinct(StringComparer.Ordinal).ToArray();
        SortedSet<string> usings = new SortedSet<string>(BaseUsings, StringComparer.Ordinal);
        StringBuilder result = new StringBuilder(source);

        foreach ((Match? match, string? ns, string? typePath) in found.Reverse())
        {
            string typeName = typePath.Split('.')[0];
            int arity = typePath.Contains('.') ? 0 : ArityAt(source, match.Index + match.Length);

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

        (int depth, int arity) = (0, 1);

        for (int i = index; i < source.Length; i++)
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
        string? directory = FeatureDirectoryOf(type);

        return directory is not null ? Path.GetFileName(directory)[FeaturesFolderPrefix.Length..] : NamespaceFeatureOf(type);
    }

    // The innermost Features.* folder holding the request, as a full path.
    private static string? FeatureDirectoryOf(TypeFacts type)
    {
        string[] segments = type.Location.FilePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        int index = Array.FindLastIndex(segments, segment => segment.StartsWith(FeaturesFolderPrefix, StringComparison.Ordinal));

        return index < 0 ? null : string.Join(Path.DirectorySeparatorChar, segments[..(index + 1)]);
    }

    // The second-to-last namespace segment: VerticalSlice.Api.Features.Auth.Commands gives "Auth".
    private static string NamespaceFeatureOf(TypeFacts type)
    {
        string[] parts = type.Namespace.Split('.');

        return parts.Length >= 2 ? parts[^2] : type.Namespace;
    }

    private static string Literal(string value) => SymbolDisplay.FormatLiteral(value, quote: true);
}
