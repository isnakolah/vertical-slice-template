using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using VerticalSlice.Api.Tests.Integration.Errors;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>
/// ELG024: a feature key is stored and never changes, so it's written once, as a const in FeatureKeys, and every
/// [FeatureFlag] names that const.
/// </summary>
public class FeatureKeyAnalyzerTests
{
    // Declared in the snippet's global namespace, so it takes precedence over the app's own VerticalSlice.Api.FeatureKeys.
    private const string Keys = """
        public static partial class FeatureKeys
        {
            public const string Billing = "Billing";

            public static class Things
            {
                public const string Create = "Features.Things.ThingCreate";
            }
        }

        public static class OtherKeys
        {
            public const string Create = "Features.Things.ThingCreate";
        }

        """;

    [Theory(DisplayName = "ELG024: a key that isn't one FeatureKeys constant is an error")]
    [InlineData("\"Features.Things.ThingCreate\"")]
    [InlineData("key: \"Features.Things.ThingCreate\"")]
    [InlineData("OtherKeys.Create")]
    [InlineData("FeatureKeys.Billing + \".Create\"")]
    [InlineData("$\"{FeatureKeys.Billing}.Create\"")]
    public async Task KeyThatIsntAFeatureKeysConstant_IsAnError(string argument)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeFeatureKeys(Keys + $$"""
            [FeatureFlag({{argument}}, FeatureKind.Release)]
            public sealed record ThingCreateCommand;
            """);

        diagnostics.Should().ContainSingle().Which.Should().Match<Diagnostic>(d =>
            d.Id == "ELG024" && d.Severity == DiagnosticSeverity.Error && d.GetMessage().Contains("'ThingCreateCommand'"));
    }

    [Theory(DisplayName = "ELG024: a const in FeatureKeys, or a class nested in it, passes")]
    [InlineData("FeatureKeys.Things.Create")]
    [InlineData("FeatureKeys.Billing")]
    [InlineData("key: FeatureKeys.Things.Create")]
    [InlineData("kind: FeatureKind.Release, key: FeatureKeys.Things.Create")]
    public async Task FeatureKeysConstant_Passes(string arguments)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeFeatureKeys(Keys + $$"""
            [FeatureFlag({{arguments}})]
            public sealed record ThingCreateCommand;
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ELG024: the app's own keys pass")]
    public async Task AppFeatureKeys_Pass()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeFeatureKeys("""
            [FeatureFlag(VerticalSlice.Api.FeatureKeys.Todos.Complete, FeatureKind.Operational)]
            public sealed record ThingCompleteCommand;
            """);

        diagnostics.Should().BeEmpty();
    }
}
