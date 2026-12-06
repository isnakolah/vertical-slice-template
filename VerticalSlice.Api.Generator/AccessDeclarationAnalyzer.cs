using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace VerticalSlice.Api.Generator;

/// <summary>
/// Makes every routed request say who may call it. The app has no fallback authorization policy, so a request with
/// neither <c>[Authorize]</c> nor <c>[AllowAnonymous]</c> is open to anyone: ET0014 turns that silent default into a
/// decision someone wrote down. Attributes on a base type count, as they do for the endpoint writer, and so does any
/// attribute implementing ASP.NET's <c>IAuthorizeData</c> or <c>IAllowAnonymous</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AccessDeclarationAnalyzer : DiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor AccessNotDeclared = new(
        "ET0014",
        "Routed request doesn't say who may call it",
        "'{0}' has a route but neither [Authorize] nor [AllowAnonymous]; add [Authorize] (a 401 for callers without a valid token) or, for an endpoint anyone may call, [AllowAnonymous]",
        "ErrorHandling",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(AccessNotDeclared);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(start =>
        {
            INamedTypeSymbol? authorizeData = start.Compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Authorization.IAuthorizeData");
            INamedTypeSymbol? allowAnonymous = start.Compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Authorization.IAllowAnonymous");

            // Without ASP.NET's authorization types there's nothing to declare access with.
            if (authorizeData is null || allowAnonymous is null)
                return;

            start.RegisterSymbolAction(ctx => Analyze(ctx, authorizeData, allowAnonymous), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol authorizeData, INamedTypeSymbol allowAnonymous)
    {
        INamedTypeSymbol type = (INamedTypeSymbol)context.Symbol;

        if (type.IsAbstract || type.TypeKind is not (TypeKind.Class or TypeKind.Struct) || !TypeFactsExtractor.HasRoute(type))
            return;

        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.GetAttributes().Any(attribute => Declares(attribute, authorizeData) || Declares(attribute, allowAnonymous)))
                return;
        }

        context.ReportDiagnostic(Diagnostic.Create(AccessNotDeclared, type.Locations.FirstOrDefault(), type.Name));
    }

    private static bool Declares(AttributeData attribute, INamedTypeSymbol accessInterface) =>
        attribute.AttributeClass?.AllInterfaces.Contains(accessInterface, SymbolEqualityComparer.Default) == true;
}
