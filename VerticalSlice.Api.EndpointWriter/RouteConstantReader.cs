using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace VerticalSlice.Api.Generator;

/// <summary>Finds the constant a route attribute names, which only its syntax still shows.</summary>
internal sealed class RouteConstantReader(CSharpCompilation compilation)
{
    private const string RouteParameter = "route";

    /// <summary>Returns the constant as <c>global::</c>-qualified source text, or null when the route is written out.</summary>
    public string? Read(TypeFacts request)
    {
        INamedTypeSymbol? type = compilation.GetTypeByMetadataName(request.ClrFullName);

        if (type is null
            || TypeFactsExtractor.FindRouteAttribute(type) is not { } attribute
            || attribute.ApplicationSyntaxReference?.GetSyntax() is not AttributeSyntax syntax
            || RouteArgumentOf(syntax, attribute) is not { } argument)
            return null;

        ISymbol? symbol = compilation.GetSemanticModel(syntax.SyntaxTree).GetSymbolInfo(argument.Expression).Symbol;

        return symbol is IFieldSymbol { IsConst: true } constant
            ? $"{constant.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{constant.Name}"
            : null;
    }

    private static AttributeArgumentSyntax? RouteArgumentOf(AttributeSyntax syntax, AttributeData attribute)
    {
        SeparatedSyntaxList<AttributeArgumentSyntax> arguments = syntax.ArgumentList?.Arguments ?? [];

        AttributeArgumentSyntax? named = arguments.FirstOrDefault(argument => argument.NameColon?.Name.Identifier.Text == RouteParameter);

        if (named is not null)
            return named;

        int position = attribute.AttributeConstructor?.Parameters.ToList().FindIndex(parameter => parameter.Name == RouteParameter) ?? -1;

        return position >= 0 && position < arguments.Count && arguments[position].NameColon is null && arguments[position].NameEquals is null
            ? arguments[position]
            : null;
    }
}
