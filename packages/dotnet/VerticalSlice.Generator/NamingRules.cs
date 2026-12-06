using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace VerticalSlice.Api.Generator;

/// <summary>
/// Names the project spells one way only. DTO is written in capitals wherever it's a word of a name:
/// <c>LoginResponseDTO</c>, <c>UserCreateRequestDTO</c>, <c>ICreateDTO</c>, <c>userDTO</c>. A name that starts with it, such as a
/// local called <c>dto</c>, stays lower case. Every declaration is checked, so the rule holds as code is written.
/// </summary>
internal static class NamingRules
{
    private static readonly DiagnosticDescriptor DtoSpelling = new(
        id: "ELG016",
        title: "DTO isn't written in capitals",
        messageFormat: "'{0}' spells DTO as 'Dto'. Write it in capitals: '{1}'.",
        category: "VerticalSlice.Naming",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static void Register(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Misspelling> misspelled = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => DeclaredName(node) is { } name && Misspells(name.ValueText),
                transform: static (ctx, _) =>
                {
                    SyntaxToken name = DeclaredName(ctx.Node)!.Value;
                    Location location = name.GetLocation();

                    return new Misspelling(name.ValueText, location.SourceTree?.FilePath ?? "", location.SourceSpan, location.GetLineSpan().Span);
                });

        context.RegisterSourceOutput(misspelled, static (spc, found) =>
            spc.ReportDiagnostic(Diagnostic.Create(
                DtoSpelling,
                Location.Create(found.FilePath, found.Span, found.LineSpan),
                found.Name,
                Corrected(found.Name))));
    }

    /// <summary>Whether the name has 'Dto' as a word: followed by an upper-case letter, a digit, '_', 's' or nothing.</summary>
    internal static bool Misspells(string name) => NextMisspelling(name, 0) >= 0;

    internal static string Corrected(string name)
    {
        char[] chars = name.ToCharArray();

        for (int index = NextMisspelling(name, 0); index >= 0; index = NextMisspelling(name, index + 3))
        {
            chars[index + 1] = 'T';
            chars[index + 2] = 'O';
        }

        return new string(chars);
    }

    private static int NextMisspelling(string name, int from)
    {
        for (int index = name.IndexOf("Dto", from, StringComparison.Ordinal); index >= 0; index = name.IndexOf("Dto", index + 1, StringComparison.Ordinal))
        {
            int next = index + 3;

            // "Dtos" is the plural; 's' followed by more lower case is another word, such as "Dtostring".
            if (next < name.Length && name[next] == 's')
                next++;

            if (next == name.Length || !char.IsLower(name[next]))
                return index;
        }

        return -1;
    }

    // The identifier a node declares, for every kind of declaration that introduces a name.
    private static SyntaxToken? DeclaredName(SyntaxNode node) => node switch
    {
        BaseTypeDeclarationSyntax type => type.Identifier,
        DelegateDeclarationSyntax @delegate => @delegate.Identifier,
        MethodDeclarationSyntax method => method.Identifier,
        PropertyDeclarationSyntax property => property.Identifier,
        EventDeclarationSyntax @event => @event.Identifier,
        EnumMemberDeclarationSyntax member => member.Identifier,
        VariableDeclaratorSyntax variable => variable.Identifier,
        ParameterSyntax parameter when !parameter.Identifier.IsKind(SyntaxKind.None) => parameter.Identifier,
        TypeParameterSyntax typeParameter => typeParameter.Identifier,
        LocalFunctionStatementSyntax function => function.Identifier,
        SingleVariableDesignationSyntax designation => designation.Identifier,
        ForEachStatementSyntax forEach => forEach.Identifier,
        CatchDeclarationSyntax { Identifier.RawKind: not 0 } @catch => @catch.Identifier,
        _ => null,
    };

    private sealed record Misspelling(string Name, string FilePath, TextSpan Span, LinePositionSpan LineSpan);
}
