using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using VerticalSlice.Api.Tests.Integration.Errors;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>
/// ELG029: a request's promises are statements, which tests check, and not comments, which nothing does. Snippets are
/// declared inside the app's namespace, where the app's IHasRequestPromises is found.
/// </summary>
public class PromiseCommentAnalyzerTests
{
    private const string Namespace = """
        using Microsoft.AspNetCore.Mvc;

        namespace VerticalSlice.Api.Features.Things;

        """;

    [Theory(DisplayName = "ELG029: a comment above, inside or after a request's Promises method is an error")]
    [InlineData("// Only for its members.\n", "", "")]
    [InlineData("/// <summary>Only for its members.</summary>\n", "", "")]
    [InlineData("", "// Not by a stranger.\n", "")]
    [InlineData("", "/* Not by a stranger. */", "")]
    [InlineData("", "", " // It isn't stored yet.")]
    public async Task CommentOnPromises_IsAnError(string above, string inside, string after)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzePromiseComments(Namespace + $$"""
            public sealed record ThingSendCommand : IHasRequestPromises<ThingSendCommand>
            {
                {{above}}public static void Promises(RequestPromises<ThingSendCommand> it) => it
                    {{inside}}.IsSentBy(Audience.SignedIn)
                    .Answers();{{after}}
            }
            """);

        diagnostics.Should().ContainSingle().Which.Should().Match<Diagnostic>(d =>
            d.Id == "ELG029"
            && d.Severity == DiagnosticSeverity.Error
            && d.GetMessage().Contains("'ThingSendCommand' explains its promises in a comment")
            && d.GetMessage().Contains("because:"));
    }

    [Fact(DisplayName = "ELG029: a reason given as because:, the request's own docs, and comments elsewhere pass")]
    public async Task ReasonsAndOtherComments_Pass()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzePromiseComments(Namespace + """
            /// <summary>Send a thing</summary>
            // The request's own comment.
            public sealed record ThingSendCommand : IHasRequestPromises<ThingSendCommand>
            {
                public static void Promises(RequestPromises<ThingSendCommand> it) => it
                    .IsSentBy(Audience.Anyone, because: "the link may be opened on a device that isn't signed in")
                    .Answers();

                // Another member's comment.
                public string Shown => "thing";
            }

            public static class NotARequest
            {
                // A method that only shares the name.
                public static void Promises() { }
            }
            """);

        diagnostics.Should().BeEmpty();
    }
}
