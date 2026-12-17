using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

#if !NET5_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    // Needed for records on netstandard2.0.
    internal static class IsExternalInit;
}
#endif

namespace VerticalSlice.Generator
{
    /// <summary>Array with value equality, so pipeline models compare correctly and builds stay incremental.</summary>
    internal readonly struct EquatableArray<T>(T[] items) : IEquatable<EquatableArray<T>>, IEnumerable<T>
        where T : IEquatable<T>
    {
        private readonly T[]? _items = items;

        public bool Equals(EquatableArray<T> other) =>
            (_items ?? []).SequenceEqual(other._items ?? []);

        public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

        public override int GetHashCode()
        {
            int hash = 17;

            foreach (T item in _items ?? [])
                hash = unchecked((hash * 31) + item.GetHashCode());

            return hash;
        }

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(_items ?? [])).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>A diagnostic location that holds no reference to a syntax tree.</summary>
    internal sealed record LocationFacts(string FilePath, TextSpan Span, LinePositionSpan LineSpan)
    {
        public Location ToLocation() => Location.Create(FilePath, Span, LineSpan);

        public static LocationFacts From(Location location)
        {
            FileLinePositionSpan lineSpan = location.GetLineSpan();

            return new LocationFacts(lineSpan.Path ?? "", location.SourceSpan, lineSpan.Span);
        }
    }

    /// <summary>A closed interface a type implements.</summary>
    /// <param name="OpenName">Namespace-qualified metadata name, such as <c>VerticalSlice.Kernel.IRequest`1</c>.</param>
    /// <param name="Display">The closed type as <c>global::</c>-qualified source text.</param>
    /// <param name="FirstArgument">The first type argument as source text, if there is one.</param>
    /// <param name="FirstArgumentIsSealed">Whether nothing can derive from the first type argument.</param>
    internal sealed record InterfaceFacts(string OpenName, string Display, string? FirstArgument, bool FirstArgumentIsSealed);

    /// <summary>What a route attribute says about a request type.</summary>
    /// <param name="Verb">The method as ASP.NET's <c>Map{Verb}</c> names it: Get, Post, Put, Patch or Delete.</param>
    /// <param name="Location">For a create, the route of the resource it creates, sent in <c>Location</c>; otherwise null.</param>
    internal sealed record RouteFacts(string Verb, string Template, string Summary, string Description, string? Location = null)
    {
        /// <summary>Whether a success is a 201 naming the new resource, from <c>[CreateCommand]</c>.</summary>
        public bool Creates => Location is not null;
    }

    /// <summary>What <c>[FeatureFlag]</c> says about a request type.</summary>
    /// <param name="Kind">The <c>FeatureKind</c> member's name, such as <c>Release</c>.</param>
    internal sealed record FeatureFacts(string Key, string Kind, string? Group, string? Description);

    /// <summary>Everything the emitters need to know about one type, with no reference to symbols.</summary>
    internal sealed record TypeFacts(
        string Display,
        string ClrFullName,
        string Name,
        string Namespace,
        bool IsClass,
        bool IsConcrete,
        bool IsExported,
        bool IsReferenceable,
        bool IsOpenGeneric,
        bool HasParameterlessConstructor,
        bool HasAccessibleParameterlessConstructor,
        bool HasPublicMappingMethod,
        bool RequiresAuthorization,
        bool IsPasswordRateLimited,
        bool IsAutoMapperProfile,
        bool HasAutoMapAttribute,
        string? OptionsSection,
        RouteFacts? Route,
        FeatureFacts? Feature,
        EquatableArray<InterfaceFacts> Interfaces,
        LocationFacts Location)
    {
        public IEnumerable<InterfaceFacts> Implementing(params string[] openNames) =>
            Interfaces.Where(i => openNames.Contains(i.OpenName));
    }

    internal static class WellKnownNames
    {
        public const string RequestHandler2 = "VerticalSlice.Kernel.IRequestHandler`2";
        public const string NotificationHandler = "VerticalSlice.Kernel.INotificationHandler`1";
        public const string Request = "VerticalSlice.Kernel.IRequest`1";

        public const string EntityConfiguration = "Microsoft.EntityFrameworkCore.IEntityTypeConfiguration`1";

        public const string ExceptionHandler = "VerticalSlice.Kernel.IExceptionHandler`1";
        public const string CacheKeyBuilder = "VerticalSlice.Kernel.ICacheKeyBuilder`1";
        public const string ReadDTO = "VerticalSlice.Kernel.IViewModel`1";

        public const string PagedRequest = "VerticalSlice.Kernel.IPagedRequest";

        /// <summary>Interfaces that mark a type as an HTTP request, which must therefore declare a route.</summary>
        public static readonly string[] HttpRequestInterfaces =
        [
            PagedRequest,
        ];

        /// <summary>AutoMapper's assembly scan registered these with DI. Generated code doesn't.</summary>
        public static readonly string[] AutoMapperHelpers =
        [
            "AutoMapper.IValueResolver`3",
            "AutoMapper.IMemberValueResolver`4",
            "AutoMapper.ITypeConverter`2",
            "AutoMapper.IValueConverter`2",
            "AutoMapper.IMappingAction`2",
        ];

        public const string QueryAttribute = "VerticalSlice.Kernel.QueryAttribute";
        public const string CreateCommandAttribute = "VerticalSlice.Kernel.CreateCommandAttribute";
        public const string ActionCommandAttribute = "VerticalSlice.Kernel.ActionCommandAttribute";
        public const string UpdateCommandAttribute = "VerticalSlice.Kernel.UpdateCommandAttribute";
        public const string PatchCommandAttribute = "VerticalSlice.Kernel.PatchCommandAttribute";
        public const string DeleteCommandAttribute = "VerticalSlice.Kernel.DeleteCommandAttribute";
        public const string AppliesToMethodsAttribute = "VerticalSlice.Kernel.AppliesToMethodsAttribute";
        public const string OptionsAttribute = "VerticalSlice.Kernel.OptionsAttribute";
        public const string PasswordRateLimitedAttribute = "VerticalSlice.Kernel.PasswordRateLimitedAttribute";
        public const string FeatureFlagAttribute = "VerticalSlice.Kernel.FeatureFlagAttribute";
        public const string ControlPlaneRequest = "VerticalSlice.Kernel.IControlPlaneRequest";
        public const string AppliesWhenAttributedAttribute = "VerticalSlice.Kernel.AppliesWhenAttributedAttribute";
        public const string AppliesWhenImplementedAttribute = "VerticalSlice.Kernel.AppliesWhenImplementedAttribute";
        public const string SkipsWhenImplementedAttribute = "VerticalSlice.Kernel.SkipsWhenImplementedAttribute";
        public const string EndpointFiltersAttribute = "VerticalSlice.Kernel.EndpointFiltersAttribute";
        public const string PipelineStepsAttribute = "VerticalSlice.Kernel.PipelineStepsAttribute";
        public const string PipelineStep2 = "VerticalSlice.Kernel.IPipelineStep`2";
        public const string RequestPipeline2 = "VerticalSlice.Kernel.IRequestPipeline`2";
        public const string Done = "VerticalSlice.Kernel.Done";
        public const string ValidationFilter1 = "VerticalSlice.Kernel.ValidationFilter`1";
        public const string AppliesWhenValidatedAttribute = "VerticalSlice.Kernel.AppliesWhenValidatedAttribute";
        public const string Validatable = ValidatedTypes.Validatable;
        public const string HttpValidationProblemDetails = "Microsoft.AspNetCore.Http.HttpValidationProblemDetails";
        public const string StrongId = "VerticalSlice.Kernel.Id";

        /// <summary>
        /// Every type of this project that the generator and endpoint writer find by name. A rename the
        /// strings miss would make them quietly skip work, so each must resolve or the build fails (ELG008).
        /// </summary>
        public static readonly string[] ProjectTypes =
        [
            RequestHandler2, NotificationHandler, Request, ExceptionHandler, CacheKeyBuilder, ReadDTO,
            ..HttpRequestInterfaces,
            QueryAttribute, CreateCommandAttribute, ActionCommandAttribute, UpdateCommandAttribute, PatchCommandAttribute,
            DeleteCommandAttribute, AppliesToMethodsAttribute, OptionsAttribute, PasswordRateLimitedAttribute, FeatureFlagAttribute,
            ControlPlaneRequest, AppliesWhenImplementedAttribute, SkipsWhenImplementedAttribute, AppliesWhenAttributedAttribute, EndpointFiltersAttribute, PipelineStepsAttribute,
            PipelineStep2, RequestPipeline2, Done, ValidationFilter1, StrongId,
            AppliesWhenValidatedAttribute, Validatable,
        ];

        public static readonly HashSet<string> Relevant =
        [
            RequestHandler2, NotificationHandler, Request,
            EntityConfiguration, ExceptionHandler, CacheKeyBuilder, ReadDTO,
            ControlPlaneRequest,
            ..HttpRequestInterfaces,
            ..AutoMapperHelpers,
        ];
    }

    internal static class TypeFactsExtractor
    {
        private static readonly SymbolDisplayFormat ClrNamespaceFormat = new(
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

        /// <summary>Returns the facts for a type, or null when no scan would be interested in it.</summary>
        /// <summary>Whether the type carries a route attribute, so its endpoint needs a pipeline to call.</summary>
        public static bool HasRoute(INamedTypeSymbol type) => FindRouteAttribute(type) is not null;

        public static TypeFacts? Extract(INamedTypeSymbol type)
        {
            InterfaceFacts[] interfaces = type.AllInterfaces
                .Select(i => (Interface: i, OpenName: OpenNameOf(i)))
                .Where(x => WellKnownNames.Relevant.Contains(x.OpenName))
                .Select(x => new InterfaceFacts(
                    x.OpenName,
                    x.Interface.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    x.Interface.TypeArguments.FirstOrDefault()?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    x.Interface.TypeArguments.FirstOrDefault() is { } argument && (argument.IsSealed || argument.IsValueType)))
                .ToArray();

            AttributeData? options = FindAttribute(type, WellKnownNames.OptionsAttribute);
            RouteFacts? route = ReadRoute(type);
            bool isProfile = IsAutoMapperProfile(type);
            bool hasAutoMap = FindAttribute(type, "AutoMapper.AutoMapAttribute") is not null;
            // A declared flag is reason enough: its key is checked (ELG021, ELG022) and listed whatever else the type is.
            FeatureFacts? feature = ReadFeature(type);

            if (interfaces.Length == 0 && options is null && route is null && !isProfile && !hasAutoMap && feature is null)
                return null;

            IMethodSymbol? parameterlessConstructor = ParameterlessConstructorOf(type);

            return new TypeFacts(
                Display: type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                ClrFullName: ClrFullNameOf(type),
                Name: type.Name,
                Namespace: type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString(ClrNamespaceFormat),
                IsClass: type.TypeKind == TypeKind.Class,
                IsConcrete: type.TypeKind is TypeKind.Class or TypeKind.Struct && !type.IsAbstract && !type.IsStatic,
                IsExported: ChainOf(type).All(t => t.DeclaredAccessibility == Accessibility.Public),
                IsReferenceable: IsReferenceable(type),
                IsOpenGeneric: ChainOf(type).Any(t => t.TypeParameters.Length > 0),
                HasParameterlessConstructor: parameterlessConstructor is not null,
                HasAccessibleParameterlessConstructor: parameterlessConstructor is
                    { DeclaredAccessibility: Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal },
                HasPublicMappingMethod: HasPublicMappingMethod(type),
                RequiresAuthorization: FindAttribute(type, "Microsoft.AspNetCore.Authorization.AuthorizeAttribute") is not null,
                IsPasswordRateLimited: FindAttribute(type, WellKnownNames.PasswordRateLimitedAttribute) is not null,
                IsAutoMapperProfile: isProfile,
                HasAutoMapAttribute: hasAutoMap,
                OptionsSection: options is null ? null : ReadOptionsSection(options, type),
                Route: route,
                Feature: feature,
                Interfaces: new EquatableArray<InterfaceFacts>(interfaces),
                Location: LocationFacts.From(type.Locations.FirstOrDefault() ?? Microsoft.CodeAnalysis.Location.None));
        }

        private static string OpenNameOf(INamedTypeSymbol type) =>
            type.ContainingNamespace is { IsGlobalNamespace: false } ns
                ? $"{ns.ToDisplayString()}.{type.MetadataName}"
                : type.MetadataName;

        private static IEnumerable<INamedTypeSymbol> ChainOf(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
                yield return current;
        }

        // Matches Type.FullName, which uses '+' for nesting.
        private static string ClrFullNameOf(INamedTypeSymbol type)
        {
            IEnumerable<string> names = ChainOf(type).Reverse().Select(t => t.MetadataName);
            string nesting = string.Join("+", names);

            return type.ContainingNamespace.IsGlobalNamespace
                ? nesting
                : $"{type.ContainingNamespace.ToDisplayString(ClrNamespaceFormat)}.{nesting}";
        }

        private static bool IsReferenceable(INamedTypeSymbol type) =>
            ChainOf(type).All(t =>
                !t.IsFileLocal
                && t.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal);

        private static bool HasPublicMappingMethod(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            {
                bool found = current.GetMembers("Mapping")
                    .OfType<IMethodSymbol>()
                    .Any(m => m.DeclaredAccessibility == Accessibility.Public);

                if (found)
                    return true;
            }

            return false;
        }

        // A struct's implicit constructor doesn't count: reflection can't see it, so EF skips those.
        private static IMethodSymbol? ParameterlessConstructorOf(INamedTypeSymbol type) =>
            type.InstanceConstructors.FirstOrDefault(c =>
                c.Parameters.Length == 0 && (type.TypeKind != TypeKind.Struct || !c.IsImplicitlyDeclared));

        private static bool IsAutoMapperProfile(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol? current = type.BaseType; current is not null; current = current.BaseType)
            {
                if (current.ToDisplayString() == "AutoMapper.Profile")
                    return true;
            }

            return false;
        }

        // Follows base types, as GetCustomAttribute<T>() does for inheritable attributes, and also
        // matches subclasses of the attribute: a custom [Authorize] must still protect an endpoint.
        private static AttributeData? FindAttribute(INamedTypeSymbol type, params string[] attributeNames)
        {
            for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            {
                AttributeData? match = current.GetAttributes().FirstOrDefault(a => MatchedAttributeName(a, attributeNames) is not null);

                if (match is not null)
                    return match;
            }

            return null;
        }

        private static string? MatchedAttributeName(AttributeData attribute, string[] attributeNames)
        {
            for (INamedTypeSymbol? current = attribute.AttributeClass; current is not null; current = current.BaseType)
            {
                string name = current.ToDisplayString();

                if (attributeNames.Contains(name))
                    return name;
            }

            return null;
        }

        private static readonly string[] RouteAttributes =
        [
            WellKnownNames.QueryAttribute,
            WellKnownNames.CreateCommandAttribute,
            WellKnownNames.ActionCommandAttribute,
            WellKnownNames.UpdateCommandAttribute,
            WellKnownNames.PatchCommandAttribute,
            WellKnownNames.DeleteCommandAttribute,
        ];

        /// <summary>The attribute that gives a request type its route, if it has one.</summary>
        public static AttributeData? FindRouteAttribute(INamedTypeSymbol type) => FindAttribute(type, RouteAttributes);

        /// <summary>The HTTP method and route template a request type's route attribute gives it, if it has one.</summary>
        internal static RouteFacts? ReadRoute(INamedTypeSymbol type)
        {
            AttributeData? attribute = FindRouteAttribute(type);

            if (attribute is null)
                return null;

            string? name = MatchedAttributeName(attribute, RouteAttributes);

            string verb = name switch
            {
                WellKnownNames.QueryAttribute => "Get",
                WellKnownNames.CreateCommandAttribute or WellKnownNames.ActionCommandAttribute => "Post",
                WellKnownNames.UpdateCommandAttribute => "Put",
                WellKnownNames.PatchCommandAttribute => "Patch",
                _ => "Delete",
            };

            return new RouteFacts(
                verb,
                ConstructorArgument(attribute, "route") as string ?? "",
                ConstructorArgument(attribute, "summary") as string ?? "",
                ConstructorArgument(attribute, "description") as string ?? "",
                name == WellKnownNames.CreateCommandAttribute ? ConstructorArgument(attribute, "location") as string ?? "" : null);
        }

        private static string ReadOptionsSection(AttributeData attribute, INamedTypeSymbol type)
        {
            foreach (KeyValuePair<string, TypedConstant> named in attribute.NamedArguments)
            {
                if (named is { Key: "SectionName", Value.Value: string section })
                    return section;
            }

            return ConstructorArgument(attribute, "sectionName") as string ?? type.Name;
        }

        // Not inherited: FeatureFlagAttribute declares Inherited = false.
        private static FeatureFacts? ReadFeature(INamedTypeSymbol type)
        {
            AttributeData? attribute = type.GetAttributes().FirstOrDefault(a =>
                a.AttributeClass?.ToDisplayString() == WellKnownNames.FeatureFlagAttribute);

            if (attribute is null)
                return null;

            return new FeatureFacts(
                // The key is required, so only code that doesn't compile leaves it out; ELG021 reports the empty key.
                ConstructorArgument(attribute, "key") as string ?? "",
                // Roslyn fills omitted optional arguments with their defaults, so this is the attribute's own default.
                EnumMemberName(attribute, "kind") ?? "Release",
                ConstructorArgument(attribute, "group") as string,
                ConstructorArgument(attribute, "description") as string);
        }

        // An enum argument arrives as its underlying number; generated code reads better with the member's name.
        private static string? EnumMemberName(AttributeData attribute, string parameterName)
        {
            if (attribute.AttributeConstructor is not { } constructor)
                return null;

            for (int i = 0; i < constructor.Parameters.Length && i < attribute.ConstructorArguments.Length; i++)
            {
                if (constructor.Parameters[i].Name != parameterName)
                    continue;

                TypedConstant argument = attribute.ConstructorArguments[i];

                return argument.Type?.GetMembers()
                    .OfType<IFieldSymbol>()
                    .FirstOrDefault(field => field.HasConstantValue && Equals(field.ConstantValue, argument.Value))
                    ?.Name;
            }

            return null;
        }

        private static object? ConstructorArgument(AttributeData attribute, string parameterName)
        {
            if (attribute.AttributeConstructor is not { } constructor)
                return null;

            System.Collections.Immutable.ImmutableArray<IParameterSymbol> parameters = constructor.Parameters;

            for (int i = 0; i < parameters.Length && i < attribute.ConstructorArguments.Length; i++)
            {
                if (parameters[i].Name == parameterName)
                    return attribute.ConstructorArguments[i].Value;
            }

            return null;
        }
    }
}
