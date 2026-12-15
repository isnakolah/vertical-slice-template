using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// Shared code is called far more often than it's read, so hovering it has to be enough: every public member of the kernel,
/// of the app's <c>Common</c> folder and of each feature's <c>Services</c> has a summary, and every argument says what to
/// pass. The compiler can't check this itself: it warns about a missing comment (CS1591), but not about one that leaves out
/// all of the arguments.
/// </summary>
public class SharedCodeDocumentationTests
{
    private const string Api = "apps/api/src/VerticalSlice.Api";

    public static TheoryData<string> SharedFolders =>
    [
        "packages/dotnet/VerticalSlice.Kernel",
        $"{Api}/Common",
        .. Directory.EnumerateDirectories(Path.Combine(RepoRoot(), Api), "Features.*")
            .Select(feature => $"{Api}/{Path.GetFileName(feature)}/Services")
            .Where(services => Directory.Exists(Path.Combine(RepoRoot(), services)))
            .Order(StringComparer.Ordinal),
    ];

    [Theory(DisplayName = "Docs: every public member of shared code says what it's for, and what each argument is")]
    [MemberData(nameof(SharedFolders))]
    public void EveryPublicMember_IsExplained(string folder)
    {
        SyntaxTree[] trees = Directory.EnumerateFiles(Path.Combine(RepoRoot(), folder), "*.cs", SearchOption.AllDirectories)
            .Where(IsWrittenByHand)
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), new CSharpParseOptions(LanguageVersion.Preview), path))
            .ToArray();

        trees.Should().NotBeEmpty();

        string[] undocumented = trees.SelectMany(tree => Undocumented(tree.GetRoot())).ToArray();

        // Every gap at once: an assertion on the list would show only the first few.
        if (undocumented.Length > 0)
            Assert.Fail($"Whoever calls these sees only what the editor shows on hover. See \"Shared members explain every argument\" in AGENTS.md.\n{string.Join("\n", undocumented)}");
    }

    [Theory(DisplayName = "Docs: what counts as explained")]
    [InlineData("/// <summary>Adds.</summary>\n/// <param name=\"count\">How many.</param>\npublic void Add(int count) { }", true)]
    [InlineData("/// <inheritdoc/>\npublic void Add(int count) { }", true)]
    [InlineData("public override string ToString() => \"\";", true)]
    [InlineData("internal void Add(int count) { }", true)]
    [InlineData("public void Add(int count) { }", false)]
    [InlineData("/// <summary> </summary>\n/// <param name=\"count\">How many.</param>\npublic void Add(int count) { }", false)]
    [InlineData("/// <summary>Adds.</summary>\npublic void Add(int count) { }", false)]
    [InlineData("/// <summary>Adds.</summary>\n/// <param name=\"count\"></param>\npublic void Add(int count) { }", false)]
    [InlineData("/// <summary>A count.</summary>\npublic sealed record Count(int Value);", false)]
    [InlineData("/// <summary>Counts.</summary>\npublic interface ICounter { int Next(); }", false)]
    [InlineData("/// <summary>Kinds.</summary>\npublic enum Kind { One }", false)]
    [InlineData("extension(string text) { public int Count() => 0; }", false)]
    public void Explained_MeansASummaryAndEveryArgument(string member, bool explained)
    {
        SyntaxNode root = CSharpSyntaxTree.ParseText($"/// <summary>Shared.</summary>\npublic static class Shared\n{{\n{member}\n}}", new CSharpParseOptions(LanguageVersion.Preview)).GetRoot();

        Undocumented(root).Any().Should().Be(!explained);
    }

    private static IEnumerable<string> Undocumented(SyntaxNode root)
    {
        foreach (MemberDeclarationSyntax member in root.DescendantNodes().OfType<MemberDeclarationSyntax>().Where(IsPublic))
        {
            XmlNodeSyntax[] comment = member.GetLeadingTrivia()
                .Select(trivia => trivia.GetStructure())
                .OfType<DocumentationCommentTriviaSyntax>()
                .SelectMany(structure => structure.Content)
                .ToArray();

            // An override with no comment shows its base member's on hover.
            bool inherits = comment.OfType<XmlEmptyElementSyntax>().Any(tag => tag.Name.ToString() == "inheritdoc")
                || member.Modifiers.Any(SyntaxKind.OverrideKeyword) && comment.Length == 0;
            XmlElementSyntax[] tags = comment.OfType<XmlElementSyntax>().Where(HasText).ToArray();
            FileLinePositionSpan at = member.SyntaxTree.GetLineSpan(member.Span);
            string name = $"{at.Path}:{at.StartLinePosition.Line + 1} {NameOf(member)}";

            // One part of a partial type carries its comment, so the others needn't.
            bool partial = member.Modifiers.Any(SyntaxKind.PartialKeyword) && comment.Length == 0;

            if (!inherits && !partial && tags.All(tag => tag.StartTag.Name.ToString() != "summary"))
                yield return $"{name}: no summary";

            if (inherits)
                continue;

            foreach (ParameterSyntax parameter in ParametersOf(member))
            {
                bool explained = tags.Any(tag => tag.StartTag.Attributes.OfType<XmlNameAttributeSyntax>().Any(attribute => attribute.Identifier.ToString() == parameter.Identifier.Text));

                if (!explained)
                    yield return $"{name}: no <param> for {parameter.Identifier.Text}";
            }
        }
    }

    // Public all the way up. An extension block has no accessibility of its own.
    private static bool IsPublic(MemberDeclarationSyntax member) =>
        member is not (BaseNamespaceDeclarationSyntax or GlobalStatementSyntax or ExtensionBlockDeclarationSyntax)
        && member.AncestorsAndSelf()
            .OfType<MemberDeclarationSyntax>()
            .Where(level => level is not (BaseNamespaceDeclarationSyntax or ExtensionBlockDeclarationSyntax))
            .All(level => level.Modifiers.Any(SyntaxKind.PublicKeyword)
                || level is EnumMemberDeclarationSyntax
                || level.Parent is InterfaceDeclarationSyntax && !level.Modifiers.Any(SyntaxKind.PrivateKeyword) && !level.Modifiers.Any(SyntaxKind.InternalKeyword));

    // Nobody names an operator's operands at a call.
    private static IEnumerable<ParameterSyntax> ParametersOf(MemberDeclarationSyntax member) => member switch
    {
        BaseMethodDeclarationSyntax method and not (OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax) => method.ParameterList.Parameters,
        TypeDeclarationSyntax { ParameterList: { } primary } => primary.Parameters,
        DelegateDeclarationSyntax callback => callback.ParameterList.Parameters,
        IndexerDeclarationSyntax indexer => indexer.ParameterList.Parameters,
        _ => [],
    };

    private static bool HasText(XmlElementSyntax tag) =>
        tag.Content.Any(node => node is not XmlTextSyntax text || text.TextTokens.Any(token => !string.IsNullOrWhiteSpace(token.ValueText)));

    private static string NameOf(MemberDeclarationSyntax member)
    {
        string own = member switch
        {
            BaseTypeDeclarationSyntax type => type.Identifier.Text,
            DelegateDeclarationSyntax callback => callback.Identifier.Text,
            MethodDeclarationSyntax method => method.Identifier.Text,
            ConstructorDeclarationSyntax => "constructor",
            PropertyDeclarationSyntax property => property.Identifier.Text,
            EnumMemberDeclarationSyntax value => value.Identifier.Text,
            BaseFieldDeclarationSyntax field => string.Join(", ", field.Declaration.Variables.Select(variable => variable.Identifier.Text)),
            _ => member.Kind().ToString(),
        };

        return member.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault(type => type is not ExtensionBlockDeclarationSyntax) is { } container
            ? $"{container.Identifier.Text}.{own}"
            : own;
    }

    private static bool IsWrittenByHand(string path)
    {
        string unix = path.Replace('\\', '/');

        return !unix.Contains("/obj/", StringComparison.Ordinal)
            && !unix.Contains("/bin/", StringComparison.Ordinal)
            && !unix.Contains("/Migrations/", StringComparison.Ordinal)
            && !File.ReadLines(path).First().StartsWith("// Written by VerticalSlice.EndpointWriter", StringComparison.Ordinal);
    }

    private static string RepoRoot([CallerFilePath] string testFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(testFile)!, "..", "..", "..", ".."));
}
