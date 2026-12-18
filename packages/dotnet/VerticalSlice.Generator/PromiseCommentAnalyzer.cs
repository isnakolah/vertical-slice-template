using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace VerticalSlice.Generator;

/// <summary>
/// ELG029: no comment in, or directly above, the <c>Promises</c> method of a request that implements
/// <c>IHasRequestPromises&lt;TRequest&gt;</c>. The promise tests check every statement and can't check a comment, so a
/// rule left to one can stop being true without anything failing (docs/adr/0010-promises.md).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PromiseCommentAnalyzer : DiagnosticAnalyzer
{
    private const string PromisesInterface = "IHasRequestPromises`1";
    private const string PromisesMethod = "Promises";

    public static readonly DiagnosticDescriptor CommentOnPromises = new(
        id: "ELG029",
        title: "Comment on a request's promises",
        messageFormat: "'{0}' explains its promises in a comment, which no test checks. State it: use a statement for what the request does, or because: for why someone may or may not send it. What clients need to know goes in the request's <remarks>. If no statement fits, the vocabulary is missing one (docs/adr/0010-promises.md).",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(CommentOnPromises);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.MethodDeclaration);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        MethodDeclarationSyntax method = (MethodDeclarationSyntax)context.Node;

        if (method.Identifier.Text != PromisesMethod
            || context.SemanticModel.GetDeclaredSymbol(method, context.CancellationToken) is not { IsStatic: true, ContainingType: { } type }
            || !type.AllInterfaces.Any(contract => contract.OriginalDefinition.MetadataName == PromisesInterface))
            return;

        // The method's first token carries the comments above it, and its last the one at the end of its line.
        foreach (SyntaxTrivia trivia in method.DescendantTrivia().Where(IsComment))
            context.ReportDiagnostic(Diagnostic.Create(CommentOnPromises, trivia.GetLocation(), type.Name));
    }

    private static bool IsComment(SyntaxTrivia trivia) => trivia.Kind() is
        SyntaxKind.SingleLineCommentTrivia
        or SyntaxKind.MultiLineCommentTrivia
        or SyntaxKind.SingleLineDocumentationCommentTrivia
        or SyntaxKind.MultiLineDocumentationCommentTrivia;
}
