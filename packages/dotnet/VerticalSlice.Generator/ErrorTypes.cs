using Microsoft.CodeAnalysis;

namespace VerticalSlice.Generator;

/// <summary>
/// The errors-as-values types (VerticalSlice.Kernel/Errors) that the generator, the analyzer and the endpoint writer key on.
/// Shared by all three, so they recognise an outcome the same way.
/// </summary>
internal static class ErrorTypes
{
    public const string Namespace = "VerticalSlice.Kernel";

    /// <summary>Metadata name of the root of every error.</summary>
    public const string Error = Namespace + ".Error";

    public const string Outcome = "Outcome";
    public const string Errors = "Errors";
    public const string OutcomeInterface = "IOutcome";
    public const string Replacements = "ErrorReplacements";

    /// <summary>Most errors one operation can declare; <c>Outcome</c>/<c>Errors</c> are generated up to this arity.</summary>
    public const int MaxErrors = 12;

    /// <summary>The start of an outcome type's fully qualified display string.</summary>
    public const string OutcomeDisplayPrefix = "global::" + Namespace + "." + Outcome + "<";

    /// <summary>Whether the type is one of the generated <c>Outcome&lt;T, ...&gt;</c> or <c>Errors&lt;...&gt;</c> unions.</summary>
    public static bool IsGeneric(ITypeSymbol? type, string name) =>
        type is INamedTypeSymbol { IsGenericType: true } named
        && named.OriginalDefinition.Name == name
        && named.OriginalDefinition.ContainingNamespace?.ToDisplayString() == Namespace;

    public static bool IsOutcome(ITypeSymbol? type) => IsGeneric(type, Outcome);

    /// <summary>Whether a fully qualified display string, such as an <c>IRequest&lt;&gt;</c> argument, is an outcome.</summary>
    public static bool IsOutcomeDisplay(string? display) =>
        display is not null && display.StartsWith(OutcomeDisplayPrefix, System.StringComparison.Ordinal);

    public static bool IsOutcomeInterface(ITypeSymbol? type) =>
        type is { Name: OutcomeInterface } && type.ContainingNamespace?.ToDisplayString() == Namespace;

    /// <summary>Whether the type is the kernel's <c>ErrorReplacements</c>, which <c>Errors&lt;...&gt;.Replace</c> returns.</summary>
    public static bool IsReplacements(ITypeSymbol? type) =>
        type is { Name: Replacements } && type.ContainingNamespace?.ToDisplayString() == Namespace;

    public static bool InheritsFrom(ITypeSymbol? type, INamedTypeSymbol baseType)
    {
        for (INamedTypeSymbol? current = type?.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
                return true;
        }

        return false;
    }

    public static bool IsOrInheritsFrom(ITypeSymbol? type, INamedTypeSymbol baseType) =>
        SymbolEqualityComparer.Default.Equals(type, baseType) || InheritsFrom(type, baseType);
}
