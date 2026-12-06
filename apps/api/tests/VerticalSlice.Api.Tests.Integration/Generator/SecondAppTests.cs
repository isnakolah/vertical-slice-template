extern alias generator;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using RegistrationsGenerator = generator::VerticalSlice.Generator.RegistrationsGenerator;
using StrongIdsGenerator = generator::VerticalSlice.Generator.StrongIdsGenerator;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>
/// The repo is laid out so that a second app (a BFF, another API) can sit beside apps/api and build on the same
/// packages/dotnet. These tests are that second app, in memory: a request and its handler in another namespace, compiled
/// against the real kernel with the real generator, and nothing from apps/api.
/// </summary>
public class SecondAppTests
{
    private const string AppNamespace = "Acme.Bff";

    private const string App = """
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.AspNetCore.Authorization;
        using VerticalSlice.Kernel;

        namespace Acme.Bff.Features.Ping;

        public static class PingErrors
        {
            public sealed record Down() : UnavailableError("ping.down", "The upstream is down")
            {
                public override string Detail => "The upstream service isn't answering. Try again shortly.";
            }
        }

        [AllowAnonymous]
        [Query("/api/v1/ping", "Ping", "Answers pong while the upstream is up.")]
        public sealed record PingQuery;

        public sealed class PingQueryHandler : IRequestHandler<PingQuery, Outcome<string, PingErrors.Down>>
        {
            public Task<Outcome<string, PingErrors.Down>> HandleAsync(PingQuery request, CancellationToken cancellationToken) =>
                Task.FromResult<Outcome<string, PingErrors.Down>>("pong");
        }

        [StrongId] public readonly partial record struct PingId;
        """;

    private static readonly Lazy<GeneratorRun> Run = new(() => GeneratorRun.Of(App));

    [Fact(DisplayName = "Second app: builds on the kernel with no errors from the compiler or the generator")]
    public void Compiles()
    {
        Run.Value.Errors.Should().BeEmpty();
    }

    [Fact(DisplayName = "Second app: its generated code is in its own namespace, not the API's")]
    public void GeneratesInItsOwnNamespace()
    {
        string pipelines = Run.Value.Source("Pipelines.g.cs");

        pipelines.Should().Contain($"namespace {AppNamespace}").And.Contain("PingQuery");
        Run.Value.AllSources.Should().NotContain("VerticalSlice.Api");
    }

    [Fact(DisplayName = "Second app: uses the kernel's Outcome unions instead of generating its own copy")]
    public void DoesntCopyTheKernelsOutcomes()
    {
        Run.Value.HintNames.Should().NotContain("Outcome.Arities.g.cs");
    }

    private sealed record GeneratorRun(ImmutableArray<Diagnostic> Errors, ImmutableDictionary<string, string> Sources)
    {
        public IEnumerable<string> HintNames => Sources.Keys;

        public string AllSources => string.Join('\n', Sources.Values);

        public string Source(string hintName) => Sources.Single(source => source.Key.EndsWith(hintName, StringComparison.Ordinal)).Value;

        public static GeneratorRun Of(string source)
        {
            IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
                .Split(Path.PathSeparator)
                .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
                .Append(MetadataReference.CreateFromFile(typeof(Error).Assembly.Location));

            CSharpParseOptions parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
            CSharpCompilation compilation = CSharpCompilation.Create(
                AppNamespace,
                [CSharpSyntaxTree.ParseText(source, parseOptions)],
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

            GeneratorDriver driver = CSharpGeneratorDriver.Create(
                [new RegistrationsGenerator().AsSourceGenerator(), new StrongIdsGenerator().AsSourceGenerator()],
                parseOptions: parseOptions,
                optionsProvider: new RootNamespaceOptions(AppNamespace));

            driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out ImmutableArray<Diagnostic> generatorDiagnostics);

            ImmutableArray<Diagnostic> errors = [.. generatorDiagnostics.Concat(output.GetDiagnostics()).Where(d => d.Severity == DiagnosticSeverity.Error)];
            ImmutableDictionary<string, string> sources = driver.GetRunResult().Results
                .SelectMany(result => result.GeneratedSources)
                .ToImmutableDictionary(generated => generated.HintName, generated => generated.SourceText.ToString());

            return new GeneratorRun(errors, sources);
        }
    }

    // What MSBuild passes the generator: build_property.RootNamespace, from the app's project.
    private sealed class RootNamespaceOptions(string rootNamespace) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(new Dictionary<string, string> { ["build_property.RootNamespace"] = rootNamespace });

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Options([]);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Options([]);

        private sealed class Options(Dictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        }
    }
}
