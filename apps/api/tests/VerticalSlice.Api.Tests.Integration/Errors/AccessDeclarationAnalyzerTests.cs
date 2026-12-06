using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Api.Tests.Integration.Errors;

/// <summary>ET0014: every routed request says who may call it, with [Authorize] or [AllowAnonymous].</summary>
public class AccessDeclarationAnalyzerTests
{
    private const string Usings = """
        using Microsoft.AspNetCore.Authorization;

        """;

    private const string Route = """[Query(route: "api/v1/things", summary: "List things", description: "Lists things.")]""";

    [Fact(DisplayName = "ET0014: a routed request with neither [Authorize] nor [AllowAnonymous] is an error")]
    public async Task RoutedRequest_WithoutAccess_IsET0014()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeAccess(Usings + $$"""
            {{Route}}
            public sealed record ThingListQuery;
            """);

        diagnostics.Select(d => d.Id).Should().Equal("ET0014");
        diagnostics[0].Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostics[0].GetMessage().Should().Contain("'ThingListQuery'");
    }

    [Theory(DisplayName = "ET0014: [Authorize], [Authorize] with a policy or [AllowAnonymous] declares access")]
    [InlineData("[Authorize]")]
    [InlineData("[Authorize(Policy = \"Admins\")]")]
    [InlineData("[AllowAnonymous]")]
    public async Task RoutedRequest_WithAccess_IsClean(string attribute)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeAccess(Usings + $$"""
            {{attribute}}
            {{Route}}
            public sealed record ThingListQuery;
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0014: access declared on a base type counts, as it does for the endpoint writer")]
    public async Task AccessOnBaseType_Counts()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeAccess(Usings + $$"""
            [Authorize]
            public abstract record SignedInRequest;

            {{Route}}
            public sealed record ThingListQuery : SignedInRequest;
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0014: an attribute of its own that implements IAuthorizeData declares access")]
    public async Task CustomAuthorizeData_Counts()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeAccess(Usings + $$"""
            public sealed class AdminsOnlyAttribute : System.Attribute, IAuthorizeData
            {
                public string? Policy { get; set; } = "Admins";
                public string? Roles { get; set; }
                public string? AuthenticationSchemes { get; set; }
            }

            [AdminsOnly]
            {{Route}}
            public sealed record ThingListQuery;
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0014: a type without a route needs no access declaration")]
    public async Task UnroutedType_IsClean()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeAccess("""
            public sealed record ThingSummary(string Name);
            """);

        diagnostics.Should().BeEmpty();
    }
}
