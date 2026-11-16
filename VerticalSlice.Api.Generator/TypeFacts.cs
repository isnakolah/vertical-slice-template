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

namespace VerticalSlice.Api.Generator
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
            var hash = 17;

            foreach (var item in _items ?? [])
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
            var lineSpan = location.GetLineSpan();

            return new LocationFacts(lineSpan.Path ?? "", location.SourceSpan, lineSpan.Span);
        }
    }

    /// <summary>A closed interface a type implements.</summary>
    /// <param name="OpenName">Namespace-qualified metadata name, such as <c>MediatR.IRequest`1</c>.</param>
    /// <param name="Display">The closed type as <c>global::</c>-qualified source text.</param>
    /// <param name="FirstArgument">The first type argument as source text, if there is one.</param>
    /// <param name="FirstArgumentIsSealed">Whether nothing can derive from the first type argument.</param>
    internal sealed record InterfaceFacts(string OpenName, string Display, string? FirstArgument, bool FirstArgumentIsSealed);

    /// <summary>What a route attribute says about a request type.</summary>
    internal sealed record RouteFacts(string Verb, string Template, string Summary, string Description);

    /// <summary>What <c>[FeatureMetadata]</c> says about a request type.</summary>
    internal sealed record FeatureFacts(string? Key, string? Group, bool EnabledByDefault);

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
        public const string RequestHandler2 = "MediatR.IRequestHandler`2";
        public const string RequestHandler1 = "MediatR.IRequestHandler`1";
        public const string NotificationHandler = "MediatR.INotificationHandler`1";
        public const string StreamRequestHandler = "MediatR.IStreamRequestHandler`2";
        public const string RequestExceptionHandler = "MediatR.IRequestExceptionHandler`3";
        public const string RequestExceptionAction = "MediatR.IRequestExceptionAction`2";
        public const string Request = "MediatR.IRequest`1";
        public const string BaseRequest = "MediatR.IBaseRequest";

        public const string Validator = "FluentValidation.IValidator`1";
        public const string EntityConfiguration = "Microsoft.EntityFrameworkCore.IEntityTypeConfiguration`1";

        public const string ExceptionHandler = "VerticalSlice.Api.IExceptionHandler`1";
        public const string CacheKeyBuilder = "VerticalSlice.Api.Common.Services.ICacheKeyBuilder`1";
        public const string ReadDto = "VerticalSlice.Api.IReadDTO`1";
        public const string CreateDto = "VerticalSlice.Api.ICreateDTO`1";

        public const string HttpRequest = "VerticalSlice.Api.IHttpRequest";
        public const string HttpRequest1 = "VerticalSlice.Api.IHttpRequest`1";

        /// <summary>Interfaces that mark a type as an HTTP request, which must therefore declare a route.</summary>
        public static readonly string[] HttpRequestInterfaces =
        [
            HttpRequest,
            HttpRequest1,
            "VerticalSlice.Api.ICachedHttpRequest`1",
            "VerticalSlice.Api.ICreateHttpRequest`1",
            "VerticalSlice.Api.IIdempotentHttpRequest",
            "VerticalSlice.Api.IIdempotentHttpRequest`1",
            "VerticalSlice.Api.ISortedPaginatedHttpRequest`3",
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

        public static readonly HashSet<string> Relevant =
        [
            RequestHandler2, RequestHandler1, NotificationHandler, StreamRequestHandler,
            RequestExceptionHandler, RequestExceptionAction, Request, BaseRequest,
            Validator, EntityConfiguration, ExceptionHandler, CacheKeyBuilder, ReadDto, CreateDto,
            ..HttpRequestInterfaces,
            ..AutoMapperHelpers,
        ];
    }

    internal static class TypeFactsExtractor
    {
        private static readonly SymbolDisplayFormat ClrNamespaceFormat = new(
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

        /// <summary>Returns the facts for a type, or null when no scan would be interested in it.</summary>
        public static TypeFacts? Extract(INamedTypeSymbol type)
        {
            var interfaces = type.AllInterfaces
                .Select(i => (Interface: i, OpenName: OpenNameOf(i)))
                .Where(x => WellKnownNames.Relevant.Contains(x.OpenName))
                .Select(x => new InterfaceFacts(
                    x.OpenName,
                    x.Interface.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    x.Interface.TypeArguments.FirstOrDefault()?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    x.Interface.TypeArguments.FirstOrDefault() is { } argument && (argument.IsSealed || argument.IsValueType)))
                .ToArray();

            var options = FindAttribute(type, "VerticalSlice.Api.OptionsAttribute");
            var route = ReadRoute(type);
            var isProfile = IsAutoMapperProfile(type);
            var hasAutoMap = FindAttribute(type, "AutoMapper.AutoMapAttribute") is not null;

            if (interfaces.Length == 0 && options is null && route is null && !isProfile && !hasAutoMap)
                return null;

            var parameterlessConstructor = ParameterlessConstructorOf(type);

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
                IsPasswordRateLimited: FindAttribute(type, "VerticalSlice.Api.PasswordRateLimitedAttribute") is not null,
                IsAutoMapperProfile: isProfile,
                HasAutoMapAttribute: hasAutoMap,
                OptionsSection: options is null ? null : ReadOptionsSection(options, type),
                Route: route,
                Feature: ReadFeature(type),
                Interfaces: new EquatableArray<InterfaceFacts>(interfaces),
                Location: LocationFacts.From(type.Locations.FirstOrDefault() ?? Microsoft.CodeAnalysis.Location.None));
        }

        private static string OpenNameOf(INamedTypeSymbol type) =>
            type.ContainingNamespace is { IsGlobalNamespace: false } ns
                ? $"{ns.ToDisplayString()}.{type.MetadataName}"
                : type.MetadataName;

        private static IEnumerable<INamedTypeSymbol> ChainOf(INamedTypeSymbol type)
        {
            for (var current = type; current is not null; current = current.ContainingType)
                yield return current;
        }

        // Matches Type.FullName, which uses '+' for nesting and is what CachedAttribute looks up at runtime.
        private static string ClrFullNameOf(INamedTypeSymbol type)
        {
            var names = ChainOf(type).Reverse().Select(t => t.MetadataName);
            var nesting = string.Join("+", names);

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
            for (var current = type; current is not null; current = current.BaseType)
            {
                var found = current.GetMembers("Mapping")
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
            for (var current = type.BaseType; current is not null; current = current.BaseType)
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
            for (var current = type; current is not null; current = current.BaseType)
            {
                var match = current.GetAttributes().FirstOrDefault(a => MatchedAttributeName(a, attributeNames) is not null);

                if (match is not null)
                    return match;
            }

            return null;
        }

        private static string? MatchedAttributeName(AttributeData attribute, string[] attributeNames)
        {
            for (var current = attribute.AttributeClass; current is not null; current = current.BaseType)
            {
                var name = current.ToDisplayString();

                if (attributeNames.Contains(name))
                    return name;
            }

            return null;
        }

        private static readonly string[] RouteAttributes =
        [
            "VerticalSlice.Api.QueryAttribute",
            "VerticalSlice.Api.CreateCommandAttribute",
            "VerticalSlice.Api.UpdateCommandAttribute",
            "VerticalSlice.Api.DeleteCommandAttribute",
        ];

        /// <summary>The attribute that gives a request type its route, if it has one.</summary>
        public static AttributeData? FindRouteAttribute(INamedTypeSymbol type) => FindAttribute(type, RouteAttributes);

        private static RouteFacts? ReadRoute(INamedTypeSymbol type)
        {
            var attribute = FindRouteAttribute(type);

            if (attribute is null)
                return null;

            var verb = MatchedAttributeName(attribute, RouteAttributes) switch
            {
                "VerticalSlice.Api.QueryAttribute" => "Get",
                "VerticalSlice.Api.CreateCommandAttribute" => "Post",
                "VerticalSlice.Api.UpdateCommandAttribute" => "Put",
                _ => "Delete",
            };

            return new RouteFacts(
                verb,
                ConstructorArgument(attribute, "route") as string ?? "",
                ConstructorArgument(attribute, "summary") as string ?? "",
                ConstructorArgument(attribute, "description") as string ?? "");
        }

        private static string ReadOptionsSection(AttributeData attribute, INamedTypeSymbol type)
        {
            foreach (var named in attribute.NamedArguments)
            {
                if (named is { Key: "SectionName", Value.Value: string section })
                    return section;
            }

            return ConstructorArgument(attribute, "sectionName") as string ?? type.Name;
        }

        // Not inherited: FeatureMetadataAttribute declares Inherited = false.
        private static FeatureFacts? ReadFeature(INamedTypeSymbol type)
        {
            var attribute = type.GetAttributes().FirstOrDefault(a =>
                a.AttributeClass?.ToDisplayString() == "VerticalSlice.Api.Features.FeatureManagement.Attributes.FeatureMetadataAttribute");

            return attribute is null
                ? null
                : new FeatureFacts(
                    ConstructorArgument(attribute, "key") as string,
                    ConstructorArgument(attribute, "group") as string,
                    ConstructorArgument(attribute, "enabledByDefault") is true);
        }

        private static object? ConstructorArgument(AttributeData attribute, string parameterName)
        {
            if (attribute.AttributeConstructor is not { } constructor)
                return null;

            var parameters = constructor.Parameters;

            for (var i = 0; i < parameters.Length && i < attribute.ConstructorArguments.Length; i++)
            {
                if (parameters[i].Name == parameterName)
                    return attribute.ConstructorArguments[i].Value;
            }

            return null;
        }
    }
}
