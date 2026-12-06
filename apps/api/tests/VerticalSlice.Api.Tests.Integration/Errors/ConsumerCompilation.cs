using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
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
