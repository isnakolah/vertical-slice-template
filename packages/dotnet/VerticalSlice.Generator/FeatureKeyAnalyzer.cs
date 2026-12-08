using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace VerticalSlice.Generator;

/// <summary>
/// ELG024: a <c>[FeatureFlag]</c> key names a <c>const</c> in a class called <c>FeatureKeys</c> (or one nested in it),
/// such as <c>FeatureKeys.Todos.Complete</c>. A key is a stored row that must never change, so each one is written in
/// exactly one place, beside every other key its feature owns, rather than as a literal on each request. The generator
/// only sees the key's value, so this rule reads the attribute's syntax.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FeatureKeyAnalyzer : DiagnosticAnalyzer
{
    private const string KeysClass = "FeatureKeys";

    public static readonly DiagnosticDescriptor KeyNotAConstant = new(
        id: "ELG024",
        title: "Feature flag key isn't a FeatureKeys constant",
        messageFormat: "'{0}' writes its feature key as '{1}'. Name a const in FeatureKeys instead, such as FeatureKeys.Todos.Complete, declared in Features.<Feature>/FeatureKeys.cs: the key is stored, so it's written once, where every key the feature owns is listed.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(KeyNotAConstant);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.GetTypeByMetadataName(WellKnownNames.FeatureFlagAttribute) is not { } featureFlag)
                return;

            start.RegisterSyntaxNodeAction(ctx => Analyze(ctx, featureFlag), SyntaxKind.Attribute);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol featureFlag)
    {
        AttributeSyntax attribute = (AttributeSyntax)context.Node;

        if (context.SemanticModel.GetSymbolInfo(attribute, context.CancellationToken).Symbol is not IMethodSymbol constructor
            || !SymbolEqualityComparer.Default.Equals(constructor.ContainingType, featureFlag)
            || KeyArgument(attribute) is not { } key)
            return;

        if (context.SemanticModel.GetSymbolInfo(key, context.CancellationToken).Symbol is IFieldSymbol { IsConst: true } field
            && DeclaredInFeatureKeys(field))
            return;

        string requestName = attribute.FirstAncestorOrSelf<BaseTypeDeclarationSyntax>()?.Identifier.Text ?? "?";
        context.ReportDiagnostic(Diagnostic.Create(KeyNotAConstant, key.GetLocation(), requestName, key.ToString()));
    }

    // The key is the first positional argument, unless it's passed by name as key: "...".
    private static ExpressionSyntax? KeyArgument(AttributeSyntax attribute)
    {
        if (attribute.ArgumentList is not { } list)
            return null;

        AttributeArgumentSyntax? named = list.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.Text == "key");
        if (named is not null)
            return named.Expression;

        return list.Arguments.FirstOrDefault(a => a.NameColon is null && a.NameEquals is null)?.Expression;
    }

    private static bool DeclaredInFeatureKeys(IFieldSymbol field)
    {
        for (INamedTypeSymbol? type = field.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.Name == KeysClass)
                return true;
        }

        return false;
    }
}
