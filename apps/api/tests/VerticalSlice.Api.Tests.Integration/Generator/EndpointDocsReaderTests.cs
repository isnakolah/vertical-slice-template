using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VerticalSlice.Generator;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>
/// What an endpoint's OpenAPI text becomes when it's written as a doc comment, and the ELG025 errors reported instead of
/// publishing text that's missing or wrong. Each case compiles a small request in memory.
/// </summary>
public class EndpointDocsReaderTests
{
    private const string Usings = """
        using System.ComponentModel;
        using System.Text.Json.Serialization;
        using Microsoft.AspNetCore.Mvc;
        using VerticalSlice.Kernel;

        namespace App;

        """;

    // What the comments below link to.
    private const string Things = """

        public enum ThingStatus { Open, Paused, Closed }
        public enum ThingKind { Only }
        public static class ThingLimits { public const int Max = 50; public static readonly int Computed = 1; }
        public sealed record ThingViewModel(string CreatedAt, [property: JsonPropertyName("display_name")] string Name);
        public sealed record ThingBody(string Title);

        [Query("api/v1/things/{id}", summary: "Get a thing", description: "Returns it.")]
        public sealed record ThingGetByIdQuery([FromRoute] int Id);
        """;

    // ---- What's published ----------------------------------------------------------------------------

    [Fact]
    public void Comment_GivesTheSummaryDescriptionAndParameters()
    {
        EndpointDocs docs = Read("""
            /// <summary>List things</summary>
            /// <remarks>Returns your things.</remarks>
            /// <param name="Status">Leave it out for all.</param>
            """);

        docs.Summary.Should().Be("\"List things\"");
        docs.Description.Should().Be("\"Returns your things.\"");
        docs.Parameters.Should().Equal(new ParameterDocs("status", "\"Leave it out for all.\""));
    }

    [Fact]
    public void AttributeText_IsPublishedAsItIs_WhenThereIsNoComment()
    {
        (EndpointDocs docs, IReadOnlyList<string> errors) = ReadSource("""
            [Query("api/v1/things", summary: "List things", description: "Returns  \"your\" things.")]
            public sealed record ThingGetListQuery;
            """);

        errors.Should().BeEmpty();
        docs.Summary.Should().Be("\"List things\"");
        docs.Description.Should().Be("\"Returns  \\\"your\\\" things.\"");
        docs.Parameters.Should().BeEmpty();
    }

    [Fact]
    public void WrappedLines_AreJoined_AndParagraphsKept()
    {
        EndpointDocs docs = Read("""
            /// <summary>
            /// List things
            /// </summary>
            /// <remarks>
            /// Returns your things,
            ///    newest first.
            /// <para>Needs a token.</para>
            /// Costs nothing.
            /// </remarks>
            """);

        docs.Summary.Should().Be("\"List things\"");
        docs.Description.Should().Be("\"Returns your things, newest first.\\n\\nNeeds a token.\\n\\nCosts nothing.\"");
    }

    [Theory]
    [InlineData("""<see cref="ThingViewModel.CreatedAt"/>""", "createdAt", "a property is the name it's sent with")]
    [InlineData("""<see cref="ThingViewModel.Name"/>""", "display_name", "its JSON name wins")]
    [InlineData("""<see cref="Page{T}.NextCursor"/>""", "nextCursor", "the kernel's types can be linked too")]
    [InlineData("""<see cref="ThingStatus"/>""", "Open, Paused or Closed", "an enum is its values")]
    [InlineData("""<see cref="ThingKind"/>""", "Only", "one value needs no list")]
    [InlineData("""<see cref="ThingStatus.Paused"/>""", "Paused", "an enum member is its name")]
    [InlineData("""<see cref="ThingLimits.Max"/>""", "50", "a constant is its value")]
    [InlineData("""<see cref="ThingGetByIdQuery"/>""", "GET /api/v1/things/{id}", "a request is its method and route")]
    [InlineData("""<see cref="ThingViewModel">the thing</see>""", "the thing", "text inside the link wins")]
    [InlineData("""<paramref name="Status"/>""", "status", "a parameter is the name it's sent with")]
    [InlineData("""<paramref name="Version"/>""", "X-Version", "its binding attribute's name wins")]
    [InlineData("""<see langword="null"/>""", "null", "a keyword is itself")]
    [InlineData("<c>limit</c>", "`limit`", "descriptions are Markdown")]
    [InlineData("""<see href="https://example.com">the guide</see>""", "[the guide](https://example.com)", "descriptions are Markdown")]
    [InlineData("a &lt; b &amp; c", "a < b & c", "escapes are undone")]
    public void Links_BecomeWhatClientsCallThem(string comment, string published, string because)
    {
        EndpointDocs docs = Read($"""
            /// <summary>List things</summary>
            /// <remarks>See {comment}.</remarks>
            """);

        docs.Description.Should().Be($"\"See {published}.\"", because);
    }

    [Fact]
    public void LinkToAnError_AsksForItsCode()
    {
        EndpointDocs docs = Read("""
            /// <summary>List things</summary>
            /// <remarks>A bad cursor is a 400 <see cref="PagingErrors.InvalidCursor"/>, always.</remarks>
            """);

        docs.Description.Should().Be("\"A bad cursor is a 400 \" + global::VerticalSlice.Kernel.OutcomeHttpExtensions.CodeOf(typeof(global::VerticalSlice.Kernel.PagingErrors.InvalidCursor)) + \", always.\"");
    }

    [Fact]
    public void Summary_IsPlainText()
    {
        EndpointDocs docs = Read("""
            /// <summary>List <c>things</c></summary>
            /// <remarks>Returns them.</remarks>
            """);

        docs.Summary.Should().Be("\"List things\"", "Swagger UI doesn't show a summary as Markdown");
    }

    [Fact]
    public void SeeAlso_IsForDevelopers()
    {
        EndpointDocs docs = Read("""
            /// <summary>List things</summary>
            /// <remarks>Returns them.</remarks>
            /// <seealso cref="ThingLimits"/>
            """);

        docs.Description.Should().Be("\"Returns them.\"");
    }

    // ---- What fails the build ------------------------------------------------------------------------

    [Theory]
    [InlineData("", "needs a doc comment")]
    [InlineData("/// <remarks>Returns them.</remarks>", "has no <summary> text")]
    [InlineData("/// <summary>List things</summary>", "has no <remarks> text")]
    [InlineData("/// <summary>List things</summary><remarks> </remarks>", "has no <remarks> text")]
    [InlineData("/// <summary>List things</summary><remarks>a < b</remarks>", "isn't valid XML")]
    [InlineData("/// <summary>List things</summary><remarks>Returns them.</remarks><returns>Them.</returns>", "has a <returns>")]
    [InlineData("/// <summary>List things</summary><remarks>Returns <b>them</b>.</remarks>", "uses <b>")]
    [InlineData("""/// <summary>List things</summary><remarks>Not <see cref="Missing"/>.</remarks>""", "links to 'Missing' in its doc comment, which doesn't exist")]
    [InlineData("""/// <summary>List things</summary><remarks>Not <see cref="Missing">it</see>.</remarks>""", "links to 'Missing' in its doc comment, which doesn't exist")]
    [InlineData("""/// <summary>List things</summary><remarks>Not <see cref="ThingLimits"/>.</remarks>""", "links to 'ThingLimits' in its doc comment, which clients have no name for")]
    [InlineData("""/// <summary>List things</summary><remarks>Not <see cref="ThingLimits.Computed"/>.</remarks>""", "links to 'Computed' in its doc comment, which clients have no name for")]
    [InlineData("""/// <summary>List things</summary><remarks>Not <paramref name="Missing"/>.</remarks>""", "has a <paramref name=\"Missing\"/>")]
    [InlineData("""/// <summary>List things</summary><remarks>Returns them.</remarks><param name="Missing">What?</param>""", "has a <param name=\"Missing\">")]
    [InlineData("""/// <summary>List things</summary><remarks>Returns them.</remarks><param name="Status"></param>""", "has an empty <param name=\"Status\">")]
    [InlineData("""/// <summary>List things</summary><remarks>Returns them.</remarks><param name="Body">The thing.</param>""", "but that's the body")]
    [InlineData("""/// <summary>List things</summary><remarks>Returns them.</remarks><param name="Kind">The kind.</param>""", "in both a <param> and a [Description]")]
    public void TextThatCannotBePublished_FailsTheBuild(string comment, string message)
    {
        (_, IReadOnlyList<string> errors) = ReadSource(Request(comment));

        errors.Should().ContainSingle()
            .Which.Should().StartWith("/src/Things.cs(").And.Contain("error ELG025: 'ThingGetListQuery' ").And.Contain(message);
    }

    [Fact]
    public void TextInBothPlaces_FailsTheBuild()
    {
        (_, IReadOnlyList<string> errors) = ReadSource("""
            /// <summary>List things</summary>
            /// <remarks>Returns them.</remarks>
            [Query("api/v1/things", summary: "List things", description: "Returns them.")]
            public sealed record ThingGetListQuery;
            """);

        errors.Should().ContainSingle().Which.Should().Contain("has text in both its doc comment and its route attribute");
    }

    [Fact]
    public void CommentBelowTheAttributes_FailsTheBuild()
    {
        (_, IReadOnlyList<string> errors) = ReadSource("""
            [Query("api/v1/things")]
            /// <summary>List things</summary>
            /// <remarks>Returns them.</remarks>
            public sealed record ThingGetListQuery;
            """);

        errors.Should().ContainSingle().Which.Should().Contain("Put it above the attributes", "Roslyn ignores it there, and the endpoint would lose its text");
    }

    // ---- Helpers -------------------------------------------------------------------------------------

    private static string Request(string comment) => $$"""
        {{comment}}
        [Query("api/v1/things")]
        public sealed record ThingGetListQuery(
            [FromQuery] string? Status = null,
            [FromHeader(Name = "X-Version")] string? Version = null,
            [FromQuery, Description("The kind.")] string? Kind = null,
            [FromBody] ThingBody? Body = null);
        """;

    private static EndpointDocs Read(string comment)
    {
        (EndpointDocs docs, IReadOnlyList<string> errors) = ReadSource(Request(comment));

        errors.Should().BeEmpty();

        return docs;
    }

    private static (EndpointDocs Docs, IReadOnlyList<string> Errors) ReadSource(string source)
    {
        IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .Append(MetadataReference.CreateFromFile(typeof(Error).Assembly.Location));

        // The endpoint writer's own options: a different documentation mode would change what's read.
        CSharpCompilation compilation = CSharpCompilation.Create(
            "EndpointDocsReaderTests",
            [CSharpSyntaxTree.ParseText(Usings + source + Things, new CSharpParseOptions(LanguageVersion.Latest), "/src/Things.cs")],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)
            .Should().BeEmpty(because: "the test source must compile for its symbols to mean anything");

        EndpointDocsReader reader = new EndpointDocsReader(compilation);
        EndpointDocs docs = reader.Read(TypeFactsExtractor.Extract(compilation.GetTypeByMetadataName("App.ThingGetListQuery")!)!);

        return (docs, reader.Errors);
    }
}
