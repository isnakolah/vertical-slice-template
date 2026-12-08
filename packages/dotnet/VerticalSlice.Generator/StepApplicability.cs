using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Generator
{
    /// <summary>
    /// Decides which configured endpoint filters and pipeline steps wrap which requests. Shared by the
    /// generator, which builds pipelines, and the endpoint writer, which adds filters, so both agree.
    /// </summary>
    internal sealed class StepApplicability
    {
        public const string EndpointFiltersAttribute = WellKnownNames.EndpointFiltersAttribute;
        public const string PipelineStepsAttribute = WellKnownNames.PipelineStepsAttribute;
        private const string AppliesWhenImplementedAttribute = WellKnownNames.AppliesWhenImplementedAttribute;
        private const string SkipsWhenImplementedAttribute = WellKnownNames.SkipsWhenImplementedAttribute;
        private const string AppliesWhenValidatedAttribute = WellKnownNames.AppliesWhenValidatedAttribute;
        private const string AppliesWhenAttributedAttribute = WellKnownNames.AppliesWhenAttributedAttribute;

        private readonly Compilation _compilation;
        private readonly HashSet<ITypeSymbol> _implemented = new(SymbolEqualityComparer.Default);

        public StepApplicability(Compilation compilation)
        {
            _compilation = compilation;
            Validated = new ValidatedTypes(compilation);

            // Closed interfaces that some concrete, registrable class in this project implements,
            // such as ICacheKeyBuilder<TodoGetByIdQuery>.
            foreach (INamedTypeSymbol type in AllTypes(compilation.Assembly.GlobalNamespace))
            {
                if (type is { TypeKind: TypeKind.Class, IsAbstract: false, IsStatic: false, IsGenericType: false })
                    _implemented.UnionWith(type.AllInterfaces);
            }
        }

        /// <summary>Which types have rules: what <c>[AppliesWhenValidated]</c> checks.</summary>
        public ValidatedTypes Validated { get; }

        /// <summary>The open generic types listed in an assembly attribute, in the order listed.</summary>
        public ImmutableArray<INamedTypeSymbol> ReadConfigured(string attributeName) =>
            _compilation.Assembly.GetAttributes()
                .Where(attribute => attribute.AttributeClass?.ToDisplayString() == attributeName)
                .SelectMany(attribute => attribute.ConstructorArguments)
                .SelectMany(argument => argument.Kind == TypedConstantKind.Array ? argument.Values : ImmutableArray.Create(argument))
                .Select(argument => (argument.Value as INamedTypeSymbol)?.OriginalDefinition)
                .OfType<INamedTypeSymbol>()
                .ToImmutableArray();

        /// <summary>
        /// Whether <paramref name="openStep"/> closed over <paramref name="typeArguments"/> (the request,
        /// then for pipeline steps the response) satisfies every constraint and <c>[AppliesWhenImplemented]</c>.
        /// </summary>
        public bool AppliesTo(INamedTypeSymbol openStep, params ITypeSymbol[] typeArguments)
        {
            ImmutableArray<ITypeParameterSymbol> parameters = openStep.TypeParameters;

            if (parameters.Length != typeArguments.Length)
                return false;

            ITypeSymbol Substitute(ITypeSymbol type) => SubstituteTypeParameters(type, parameters, typeArguments);

            for (int i = 0; i < parameters.Length; i++)
            {
                if (!SatisfiesConstraints(parameters[i], typeArguments[i], Substitute))
                    return false;
            }

            foreach (AttributeData attribute in openStep.GetAttributes())
            {
                string? name = attribute.AttributeClass?.ToDisplayString();

                if (name == AppliesWhenValidatedAttribute && !Validated.IsValidated(typeArguments[0]))
                    return false;

                if (name == SkipsWhenImplementedAttribute
                    && attribute.ConstructorArguments.FirstOrDefault().Value is INamedTypeSymbol marker
                    && IsOrDerivesFrom(typeArguments[0], marker))
                    return false;

                if (name == AppliesWhenAttributedAttribute
                    && (attribute.ConstructorArguments.FirstOrDefault().Value is not INamedTypeSymbol requiredAttribute
                        || !Carries(typeArguments[0], requiredAttribute)))
                    return false;

                if (name != AppliesWhenImplementedAttribute)
                    continue;

                if (attribute.ConstructorArguments.FirstOrDefault().Value is not INamedTypeSymbol { IsGenericType: true } required)
                    return false;

                INamedTypeSymbol closed = required.OriginalDefinition.Construct(typeArguments[0]);

                if (!_implemented.Contains(closed))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Whether <paramref name="argument"/> may stand in for <paramref name="parameter"/>. Constraint types
        /// can mention the step's other type parameters (<c>where TRequest : IRequest&lt;TResponse&gt;</c>),
        /// so pass each one through <paramref name="substitute"/> before comparing.
        /// </summary>
        private bool SatisfiesConstraints(ITypeParameterSymbol parameter, ITypeSymbol argument, Func<ITypeSymbol, ITypeSymbol> substitute)
        {
            if (parameter.HasReferenceTypeConstraint && !argument.IsReferenceType)
                return false;

            // `struct` excludes Nullable<T>, as C# does.
            if (parameter.HasValueTypeConstraint
                && (!argument.IsValueType || argument.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T))
                return false;

            if (parameter.HasUnmanagedTypeConstraint && !argument.IsUnmanagedType)
                return false;

            if (parameter.HasConstructorConstraint && !HasPublicParameterlessConstructor(argument))
                return false;

            // The argument must be the constraint type, derive from it or implement it. A user-defined
            // `implicit operator` (every strongly typed ID has some) doesn't satisfy a constraint.
            foreach (ITypeSymbol constraint in parameter.ConstraintTypes)
            {
                if (!IsOrDerivesFrom(argument, substitute(constraint)))
                    return false;
            }

            return true;
        }

        // On the type itself, as [FeatureFlag] declares Inherited = false.
        private static bool Carries(ITypeSymbol type, INamedTypeSymbol attribute) =>
            type.GetAttributes().Any(applied => SymbolEqualityComparer.Default.Equals(applied.AttributeClass, attribute));

        private static bool IsOrDerivesFrom(ITypeSymbol type, ITypeSymbol target)
        {
            if (target.SpecialType == SpecialType.System_Object)
                return true;

            for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(current, target))
                    return true;
            }

            return type.AllInterfaces.Any(implemented => SymbolEqualityComparer.Default.Equals(implemented, target));
        }

        private static bool HasPublicParameterlessConstructor(ITypeSymbol type) =>
            type.IsValueType
            || (type is INamedTypeSymbol { IsAbstract: false } named
                && named.InstanceConstructors.Any(constructor => constructor.Parameters.IsEmpty && constructor.DeclaredAccessibility == Accessibility.Public));

        private static ITypeSymbol SubstituteTypeParameters(ITypeSymbol type, ImmutableArray<ITypeParameterSymbol> parameters, ITypeSymbol[] arguments)
        {
            switch (type)
            {
                case ITypeParameterSymbol typeParameter:
                    for (int i = 0; i < parameters.Length; i++)
                    {
                        if (SymbolEqualityComparer.Default.Equals(parameters[i], typeParameter))
                            return arguments[i];
                    }

                    return type;

                case IArrayTypeSymbol array:
                    return array; // Array constraints aren't allowed in C#, so there's nothing to substitute.

                case INamedTypeSymbol { IsGenericType: true } named:
                    ITypeSymbol[] substituted = named.TypeArguments
                        .Select(argument => SubstituteTypeParameters(argument, parameters, arguments))
                        .ToArray();
                    return named.OriginalDefinition.Construct(substituted);

                default:
                    return type;
            }
        }

        internal static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
        {
            foreach (INamedTypeSymbol type in ns.GetTypeMembers())
            {
                foreach (INamedTypeSymbol nested in WithNested(type))
                    yield return nested;
            }

            foreach (INamespaceSymbol child in ns.GetNamespaceMembers())
            {
                foreach (INamedTypeSymbol type in AllTypes(child))
                    yield return type;
            }
        }

        private static IEnumerable<INamedTypeSymbol> WithNested(INamedTypeSymbol type)
        {
            yield return type;

            foreach (INamedTypeSymbol? nested in type.GetTypeMembers().SelectMany(WithNested))
                yield return nested;
        }
    }
}
