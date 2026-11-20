using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Api.Generator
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
        private const string AppliesWhenValidatedAttribute = WellKnownNames.AppliesWhenValidatedAttribute;

        private readonly Compilation _compilation;
        private readonly HashSet<ITypeSymbol> _implemented = new(SymbolEqualityComparer.Default);

        public StepApplicability(Compilation compilation)
        {
            _compilation = compilation;
            Validated = new ValidatedTypes(compilation);

            // Closed interfaces that some concrete, registrable class in this project implements,
            // such as ICacheKeyBuilder<TodoGetByIdQuery>.
            foreach (var type in AllTypes(compilation.Assembly.GlobalNamespace))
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
            var parameters = openStep.TypeParameters;

            if (parameters.Length != typeArguments.Length)
                return false;

            ITypeSymbol Substitute(ITypeSymbol type) => SubstituteTypeParameters(type, parameters, typeArguments);

            for (var i = 0; i < parameters.Length; i++)
            {
                if (!SatisfiesConstraints(parameters[i], typeArguments[i], Substitute))
                    return false;
            }

            foreach (var attribute in openStep.GetAttributes())
            {
                var name = attribute.AttributeClass?.ToDisplayString();

                if (name == AppliesWhenValidatedAttribute && !Validated.IsValidated(typeArguments[0]))
                    return false;

                if (name != AppliesWhenImplementedAttribute)
                    continue;

                if (attribute.ConstructorArguments.FirstOrDefault().Value is not INamedTypeSymbol { IsGenericType: true } required)
                    return false;

                var closed = required.OriginalDefinition.Construct(typeArguments[0]);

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
            // TODO(human): return false when argument breaks any of parameter's constraints.
            return true;
        }

        private static ITypeSymbol SubstituteTypeParameters(ITypeSymbol type, ImmutableArray<ITypeParameterSymbol> parameters, ITypeSymbol[] arguments)
        {
            switch (type)
            {
                case ITypeParameterSymbol typeParameter:
                    for (var i = 0; i < parameters.Length; i++)
                    {
                        if (SymbolEqualityComparer.Default.Equals(parameters[i], typeParameter))
                            return arguments[i];
                    }

                    return type;

                case IArrayTypeSymbol array:
                    return array; // Array constraints aren't allowed in C#, so there's nothing to substitute.

                case INamedTypeSymbol { IsGenericType: true } named:
                    var substituted = named.TypeArguments
                        .Select(argument => SubstituteTypeParameters(argument, parameters, arguments))
                        .ToArray();
                    return named.OriginalDefinition.Construct(substituted);

                default:
                    return type;
            }
        }

        internal static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
        {
            foreach (var type in ns.GetTypeMembers())
            {
                foreach (var nested in WithNested(type))
                    yield return nested;
            }

            foreach (var child in ns.GetNamespaceMembers())
            {
                foreach (var type in AllTypes(child))
                    yield return type;
            }
        }

        private static IEnumerable<INamedTypeSymbol> WithNested(INamedTypeSymbol type)
        {
            yield return type;

            foreach (var nested in type.GetTypeMembers().SelectMany(WithNested))
                yield return nested;
        }
    }
}
