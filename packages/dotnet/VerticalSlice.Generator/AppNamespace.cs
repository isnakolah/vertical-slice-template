using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace VerticalSlice.Generator;

/// <summary>
/// Which side of VerticalSlice.Kernel a compilation is on, and the namespace generated code goes in.
/// <para>
/// The kernel is the assembly that declares <see cref="ErrorTypes.Error"/>: it gets the <c>Outcome</c>/<c>Errors</c>
/// unions and nothing else. Every other compilation is an app, which references the kernel and gets its registrations,
/// pipelines, validators and endpoints, declared in its own root namespace, so two apps (an API and a BFF, say) each
/// have their own and neither borrows the other's name.
/// </para>
/// Emitters write <see cref="Token"/> wherever the app's namespace goes; <see cref="Apply"/> fills it in.
/// </summary>
internal static class AppNamespace
{
    public const string Token = "__AppNamespace__";

    /// <summary>Whether <paramref name="compilation"/> is the kernel itself, rather than an app referencing it.</summary>
    public static bool IsKernel(Compilation compilation) =>
        compilation.GetTypeByMetadataName(ErrorTypes.Error) is { } error
        && SymbolEqualityComparer.Default.Equals(error.ContainingAssembly, compilation.Assembly);

    /// <summary>The project's <c>RootNamespace</c>, or the assembly name when MSBuild doesn't pass it.</summary>
    public static IncrementalValueProvider<string> Provider(IncrementalGeneratorInitializationContext context) =>
        context.AnalyzerConfigOptionsProvider
            .Select(static (options, _) => options.GlobalOptions.TryGetValue("build_property.RootNamespace", out string? ns) ? ns : null)
            .Combine(context.CompilationProvider.Select(static (compilation, _) => compilation.AssemblyName))
            .Select(static (pair, _) => !string.IsNullOrWhiteSpace(pair.Left) ? pair.Left! : pair.Right ?? "App");

    public static string Apply(string source, string appNamespace) => source.Replace(Token, appNamespace);
}
