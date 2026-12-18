using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using VerticalSlice.Generator;

namespace VerticalSlice.Api.Tests.Integration.Errors;

/// <summary>
/// Compiles a snippet the way a feature sees errors as values: against the real kernel and app assemblies, with
/// nullable on. Snippets use the app's real errors, such as <see cref="Features.Todos.TodoErrors"/>.
/// </summary>
internal static class ConsumerCompilation
{
    private const string Usings = """
        using System;
        using VerticalSlice.Api;
        using VerticalSlice.Api.Features.Todos;
        using VerticalSlice.Kernel;

        """;

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);

    private static readonly Lazy<MetadataReference[]> FrameworkReferences = new(() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToArray());

    /// <summary>Compiler warnings and errors for the snippet, compiled against the app.</summary>
    public static ImmutableArray<Diagnostic> Compile(string source) =>
        [.. Create(Usings + source, withApp: true).GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning)];

    /// <summary>The <see cref="ErrorHandlingAnalyzer"/>'s diagnostics for the snippet, compiled against the app.</summary>
    public static Task<ImmutableArray<Diagnostic>> Analyze(string source) => AnalyzeCompilation(Create(Usings + source, withApp: true));

    /// <summary>
    /// The analyzer's diagnostics for a snippet compiled without the app, so it can declare its own
    /// <c>VerticalSlice.Kernel.Error</c> (two would make the analyzer's lookup ambiguous).
    /// </summary>
    public static Task<ImmutableArray<Diagnostic>> AnalyzeStandalone(string source) => AnalyzeCompilation(Create(source, withApp: false));

    /// <summary>The <see cref="AccessDeclarationAnalyzer"/>'s diagnostics for the snippet, compiled against the app.</summary>
    public static Task<ImmutableArray<Diagnostic>> AnalyzeAccess(string source) =>
        AnalyzeCompilation(Create(Usings + source, withApp: true), new AccessDeclarationAnalyzer());

    /// <summary>The <see cref="FeatureKeyAnalyzer"/>'s diagnostics for the snippet, compiled against the app.</summary>
    public static Task<ImmutableArray<Diagnostic>> AnalyzeFeatureKeys(string source) =>
        AnalyzeCompilation(Create(Usings + source, withApp: true), new FeatureKeyAnalyzer());

    /// <summary>The <see cref="RequestRouteAnalyzer"/>'s diagnostics for the snippet, compiled against the app.</summary>
    public static Task<ImmutableArray<Diagnostic>> AnalyzeRoutes(string source) =>
        AnalyzeCompilation(Create(Usings + source, withApp: true), new RequestRouteAnalyzer());

    /// <summary>The <see cref="PromiseCommentAnalyzer"/>'s diagnostics for the snippet, compiled against the app.</summary>
    public static Task<ImmutableArray<Diagnostic>> AnalyzePromiseComments(string source) =>
        AnalyzeCompilation(Create(Usings + source, withApp: true), new PromiseCommentAnalyzer());

    /// <summary>
    /// The findings as the text a snapshot test approves: one line per diagnostic, in source order, so a change to
    /// which rule fires, where, or what it tells the developer is a diff to review.
    /// </summary>
    public static string Describe(ImmutableArray<Diagnostic> diagnostics)
    {
        if (diagnostics.IsEmpty)
            return "(no findings)";

        IEnumerable<Diagnostic> ordered = diagnostics
            .OrderBy(d => d.Location.SourceSpan.Start)
            .ThenBy(d => d.Id, StringComparer.Ordinal);

        return string.Join("\n", ordered.Select(DescribeOne));
    }

    // "ET0006 error 9:47 `error is TodoErrors.NotFound notFound`: <message>". The position is 1-based and counts the
    // prepended usings, so it moves only when the snippet does. The flagged code shows what fired without the reader
    // counting lines, and the message is read invariantly so a machine's culture can't change the snapshot.
    private static string DescribeOne(Diagnostic diagnostic)
    {
        LinePosition start = diagnostic.Location.GetLineSpan().StartLinePosition;
        string flagged = diagnostic.Location.SourceTree?.GetText().ToString(diagnostic.Location.SourceSpan) ?? "";
        string severity = diagnostic.Severity.ToString().ToLowerInvariant();

        return $"{diagnostic.Id} {severity} {start.Line + 1}:{start.Character + 1} `{OneLine(flagged)}`: "
            + diagnostic.GetMessage(CultureInfo.InvariantCulture);
    }

    // A flagged declaration can span lines; the snapshot keeps one finding per line.
    private static string OneLine(string code) => string.Join(' ', code.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeCompilation(CSharpCompilation compilation, params DiagnosticAnalyzer[] analyzers)
    {
        Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        errors.Should().BeEmpty(because: "the snippet must compile for the analyzer's findings to mean anything");

        return await compilation
            .WithAnalyzers(analyzers.Length > 0 ? [.. analyzers] : [new ErrorHandlingAnalyzer(), new ErrorsAsValuesAnalyzer()])
            .GetAnalyzerDiagnosticsAsync();
    }

    private static CSharpCompilation Create(string source, bool withApp)
    {
        IEnumerable<MetadataReference> references = withApp
            ? FrameworkReferences.Value
                .Append(MetadataReference.CreateFromFile(typeof(Error).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(global::VerticalSlice.Api.Features.Todos.TodoErrors).Assembly.Location))
            : FrameworkReferences.Value;

        return CSharpCompilation.Create(
            "ConsumerCompilation",
            [CSharpSyntaxTree.ParseText(source, ParseOptions)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    }
}
