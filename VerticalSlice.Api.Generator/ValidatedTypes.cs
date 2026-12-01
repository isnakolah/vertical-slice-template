using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Api.Generator
{
    /// <summary>What a type's generated validator does with one of its members.</summary>
    /// <param name="Name">The property.</param>
    /// <param name="IsNullChecked">A non-nullable reference: null is reported as "{Name} is required.".</param>
    /// <param name="IsNested">Its type, or for a collection its item type, has rules of its own to run.</param>
    /// <param name="IsCollection">The rules run for each item, reported as <c>name[2]</c>.</param>
    /// <param name="IsBody">A request's <c>[FromBody]</c> member: it's the JSON body itself, so it adds nothing to error keys.</param>
    // ItemType: a collection's item type, fully qualified, for the generated loop's explicitly typed variable.
    internal sealed record MemberCheck(string Name, bool IsNullChecked, bool IsNested, bool IsCollection, bool IsBody, string? ItemType = null);

    /// <summary>
    /// Decides which types have rules: those that are <c>IValidatable</c>, or hold a settable member that is,
    /// directly, as a nullable value or as collection items, at any depth. Shared by the generator, which writes
    /// their validators, and the endpoint writer, which documents their 400, so both always agree.
    /// </summary>
    internal sealed class ValidatedTypes
    {
        public const string Validatable = "VerticalSlice.Api.IValidatable";
        private const string FromBody = "Microsoft.AspNetCore.Mvc.FromBodyAttribute";

        // Members nothing binds from the request, so there's nothing to check.
        private static readonly HashSet<string> SkippedAttributes =
        [
            "Microsoft.AspNetCore.Mvc.FromServicesAttribute",
            "Microsoft.Extensions.DependencyInjection.FromKeyedServicesAttribute",
            "System.Text.Json.Serialization.JsonIgnoreAttribute",
        ];

        private readonly IAssemblySymbol _assembly;
        private readonly INamedTypeSymbol? _validatable;
        private readonly Dictionary<ITypeSymbol, bool> _known = new(SymbolEqualityComparer.Default);
        private readonly HashSet<ITypeSymbol> _visiting = new(SymbolEqualityComparer.Default);

        public ValidatedTypes(Compilation compilation)
        {
            _assembly = compilation.Assembly;
            _validatable = compilation.GetTypeByMetadataName(Validatable);
        }

        public bool IsSelfValidating(ITypeSymbol type) =>
            _validatable is not null && type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, _validatable));

        public bool IsValidated(ITypeSymbol type)
        {
            if (_validatable is null || !IsCandidate(type))
                return false;

            if (_known.TryGetValue(type, out bool known))
                return known;

            // A type that refers back to itself: the cycle alone adds no rules.
            if (!_visiting.Add(type))
                return false;

            bool result = IsSelfValidating(type)
                         || Members((INamedTypeSymbol)type).Any(member => Unwrap(member.Type).Item is { } item && IsValidated(item));

            _visiting.Remove(type);

            // A "no" worked out inside a cycle may change once the cycle's start is known, so only keep it at the top.
            if (result || _visiting.Count == 0)
                _known[type] = result;

            return result;
        }

        /// <summary>What the generated validator of <paramref name="type"/> checks, in declaration order.</summary>
        public IReadOnlyList<MemberCheck> Checks(INamedTypeSymbol type)
        {
            List<MemberCheck> checks = new List<MemberCheck>();

            foreach (IPropertySymbol member in Members(type))
            {
                (ITypeSymbol? item, bool isCollection) = Unwrap(member.Type);
                bool isNullChecked = member.Type.IsReferenceType && member.NullableAnnotation == NullableAnnotation.NotAnnotated;
                bool isNested = item is not null && IsValidated(item);

                if (isNullChecked || isNested)
                    checks.Add(new MemberCheck(member.Name, isNullChecked, isNested, isCollection && isNested, HasAttribute(member, FromBody),
                        isCollection && isNested ? item!.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : null));
            }

            return checks;
        }

        // Source types this project could write a validator for.
        private bool IsCandidate(ITypeSymbol type) =>
            type is INamedTypeSymbol { IsGenericType: false, TypeKind: TypeKind.Class or TypeKind.Struct } named
            && SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, _assembly)
            && IsReferenceable(named);

        // Settable public properties, inherited ones included: what binding or JSON fills in.
        private static IEnumerable<IPropertySymbol> Members(INamedTypeSymbol type)
        {
            HashSet<string> seen = new HashSet<string>();

            for (INamedTypeSymbol? current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
            {
                foreach (IPropertySymbol property in current.GetMembers().OfType<IPropertySymbol>())
                {
                    if (property is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public, GetMethod.DeclaredAccessibility: Accessibility.Public, SetMethod: not null }
                        && !SkippedAttributes.Any(attribute => HasAttribute(property, attribute))
                        && seen.Add(property.Name))
                        yield return property;
                }
            }
        }

        // The type whose rules apply, and whether it's a collection's items: X? gives X, X[] and List<X> give X.
        private static (ITypeSymbol? Item, bool IsCollection) Unwrap(ITypeSymbol type)
        {
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
                return (nullable.TypeArguments[0], false);

            if (type is IArrayTypeSymbol array)
                return (array.ElementType, true);

            if (type.SpecialType == SpecialType.System_String)
                return (type, false);

            INamedTypeSymbol? enumerable = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Collections_Generic_IEnumerable_T } self
                ? self
                : type.AllInterfaces.FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);

            return enumerable is not null ? (enumerable.TypeArguments[0], true) : (type, false);
        }

        // A record's positional parameter carries the attribute, not the property it becomes.
        private static bool HasAttribute(IPropertySymbol property, string attributeName)
        {
            if (property.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == attributeName))
                return true;

            return property.ContainingType.InstanceConstructors
                .SelectMany(constructor => constructor.Parameters)
                .Where(parameter => parameter.Name == property.Name)
                .Any(parameter => parameter.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == attributeName));
        }

        private static bool IsReferenceable(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
            {
                if (current.IsFileLocal || current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
                    return false;
            }

            return true;
        }
    }
}
