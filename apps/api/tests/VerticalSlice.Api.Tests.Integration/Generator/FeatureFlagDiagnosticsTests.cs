extern alias generator;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using RegistrationsGenerator = generator::VerticalSlice.Generator.RegistrationsGenerator;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>
/// ELG020–ELG022: a flag is a stored key, so the build checks what a running server can't fix. The control plane
/// can't carry one, a key has one format, and requests that share a key agree on what it is.
/// </summary>
public class FeatureFlagDiagnosticsTests
{
    private const string Usings = """
        using VerticalSlice.Kernel;

        namespace Acme.Features.Things;

        """;

    [Fact(DisplayName = "ELG020: a control-plane request can't declare a flag")]
    public void FlagOnControlPlane_IsAnError() =>
        DiagnosticsOf("""
            [FeatureFlag("Things.SignIn")]
            public sealed record SignInCommand : IControlPlaneRequest;
            """).Should().ContainSingle().Which.Should().Match<Diagnostic>(d => d.Id == "ELG020" && d.Severity == DiagnosticSeverity.Error);

    [Theory(DisplayName = "ELG021: a key is dotted segments of letters, digits, '-' and '_', each starting with a letter")]
    [InlineData("")]
    [InlineData("Things..Create")]
    [InlineData("Things.1Create")]
    [InlineData(".Things")]
    [InlineData("Things Create")]
    public void MalformedKey_IsAnError(string key) =>
        DiagnosticsOf($$"""
            [FeatureFlag("{{key}}")]
            public sealed record ThingCreateCommand;
            """).Should().ContainSingle().Which.Id.Should().Be("ELG021");

    [Fact(DisplayName = "ELG021: a key longer than the column is an error")]
    public void OverlongKey_IsAnError() =>
        DiagnosticsOf($$"""
            [FeatureFlag("Things.{{new string('a', 260)}}")]
            public sealed record ThingCreateCommand;
            """).Should().ContainSingle().Which.Id.Should().Be("ELG021");

    [Fact(DisplayName = "ELG021: well-formed keys pass")]
    public void WellFormedKeys_Pass() =>
        DiagnosticsOf("""
            [FeatureFlag("Features.Things.ThingCreate")]
            public sealed record ThingCreateCommand;

            [FeatureFlag("billing-v2_beta", FeatureKind.Release)]
            public sealed record ThingDeleteCommand;
            """).Should().BeEmpty();

    [Fact(DisplayName = "ELG022: requests sharing a key must agree on its kind, group and description")]
    public void SharedKey_ThatDisagrees_IsAnError()
    {
        ImmutableArray<Diagnostic> diagnostics = DiagnosticsOf("""
            [FeatureFlag("Things.Write", FeatureKind.Operational)]
            public sealed record ThingCreateCommand;

            [FeatureFlag("Things.Write", FeatureKind.Release)]
            public sealed record ThingDeleteCommand;
            """);

        diagnostics.Should().ContainSingle().Which.Should().Match<Diagnostic>(d => d.Id == "ELG022" && d.GetMessage().Contains("kind"));
    }

    [Fact(DisplayName = "ELG022: requests sharing a key that agree are one feature")]
    public void SharedKey_ThatAgrees_Passes() =>
        DiagnosticsOf("""
            [FeatureFlag("Things.Write", FeatureKind.Operational, "Things")]
            public sealed record ThingCreateCommand;

            [FeatureFlag("Things.Write", FeatureKind.Operational, "Things")]
            public sealed record ThingDeleteCommand;
            """).Should().BeEmpty();

    // The generator's own reports, from ELG020 on: the compile errors a test source might have are out of scope here.
    private static ImmutableArray<Diagnostic> DiagnosticsOf(string source)
    {
        IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .Append(MetadataReference.CreateFromFile(typeof(Error).Assembly.Location));

        CSharpParseOptions parseOptions = new(LanguageVersion.Preview);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "FeatureFlagDiagnosticsTests",
            [CSharpSyntaxTree.ParseText(Usings + source, parseOptions)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)
            .Should().BeEmpty(because: "the test source must compile for the generator to read it");

        CSharpGeneratorDriver.Create([new RegistrationsGenerator().AsSourceGenerator()], parseOptions: parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out ImmutableArray<Diagnostic> diagnostics);

        return [.. diagnostics.Where(d => d.Id is "ELG020" or "ELG021" or "ELG022")];
    }
}
