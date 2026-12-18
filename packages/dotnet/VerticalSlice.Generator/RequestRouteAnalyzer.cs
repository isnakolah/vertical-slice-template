using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace VerticalSlice.Generator;

/// <summary>
/// Checks what a routed request's attributes say against the request itself, so a mistake fails the build rather than
/// an endpoint at run time:
/// <list type="bullet">
/// <item>ELG026: each <c>{value}</c> in the route is a <c>[FromRoute]</c> member of the request, and each <c>[FromRoute]</c>
/// member is in the route. A route constant meant for another endpoint, such as a Location, fails here.</item>
/// <item>ELG027: no two requests answer the same method and route; ASP.NET would only find out when one is called.</item>
/// <item>ELG028: in an app that declares <c>IHasRequestPromises&lt;TRequest&gt;</c>, every routed request implements it
/// for itself, saying who may send it and what it does (docs/adr/0010-promises.md).</item>
/// </list>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RequestRouteAnalyzer : DiagnosticAnalyzer
{
    private const string FromRoute = "Microsoft.AspNetCore.Mvc.FromRouteAttribute";
    private const string PromisesInterface = "IHasRequestPromises`1";

    public static readonly DiagnosticDescriptor RouteValuesDisagree = new(
        id: "ELG026",
        title: "Route values and [FromRoute] members disagree",
        messageFormat: "'{0}' has the route \"{1}\", but {2}. Each {{value}} in the route must be a [FromRoute] member of the request, and each [FromRoute] member a value in the route: check the request is using the route constant meant for it.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor RouteTaken = new(
        id: "ELG027",
        title: "Two requests answer the same method and route",
        messageFormat: "'{0}' answers {1} {2}, as '{3}' does, so a call to it would match both. Give one of them its own route.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static readonly DiagnosticDescriptor PromisesMissing = new(
        id: "ELG028",
        title: "Routed request doesn't state its promises",
        messageFormat: "'{0}' has a route but doesn't implement IHasRequestPromises<{0}>. Say who can see what it's about, who may send it and what it does in a static Promises method, then run the promise tests, which add its lines to its snapshot in Features/Contract/Promises (docs/adr/0010-promises.md).",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    // {id}, {id:int}, {id?}, {*path} and {**path}: the name is what binds.
    private static readonly Regex RouteValue = new(@"\{\*{0,2}(?<name>[A-Za-z_][A-Za-z0-9_]*)[^}]*\}");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(RouteValuesDisagree, RouteTaken, PromisesMissing);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(start =>
        {
            INamedTypeSymbol? fromRoute = start.Compilation.GetTypeByMetadataName(FromRoute);
            ConcurrentBag<(INamedTypeSymbol Request, string Verb, string Template)> routed = new();

            start.RegisterSymbolAction(ctx =>
            {
                INamedTypeSymbol type = (INamedTypeSymbol)ctx.Symbol;

                if (type.IsAbstract || type.TypeKind is not (TypeKind.Class or TypeKind.Struct)
                    || TypeFactsExtractor.ReadRoute(type) is not { Template.Length: > 0 } route)
                    return;

                routed.Add((type, route.Verb, route.Template));

                if (fromRoute is not null && RouteValueProblem(type, route.Template, fromRoute) is { } problem)
                    ctx.ReportDiagnostic(Diagnostic.Create(RouteValuesDisagree, type.Locations.FirstOrDefault(), type.Name, route.Template, problem));

                if (MissesPromises(type, start.Compilation))
                    ctx.ReportDiagnostic(Diagnostic.Create(PromisesMissing, type.Locations.FirstOrDefault(), type.Name));
            }, SymbolKind.NamedType);

            start.RegisterCompilationEndAction(end =>
            {
                // In name order, so the first of each route, and so each report, is the same on every build.
                IEnumerable<IGrouping<string, (INamedTypeSymbol Request, string Verb, string Template)>> sharing = routed
                    .OrderBy(entry => entry.Request.ToDisplayString(), StringComparer.Ordinal)
                    .GroupBy(entry => $"{entry.Verb.ToUpperInvariant()} {Normalized(entry.Template)}");

                foreach (IGrouping<string, (INamedTypeSymbol Request, string Verb, string Template)> group in sharing)
                {
                    (INamedTypeSymbol first, _, _) = group.First();

                    foreach ((INamedTypeSymbol other, string verb, string template) in group.Skip(1))
                    {
                        end.ReportDiagnostic(Diagnostic.Create(
                            RouteTaken, other.Locations.FirstOrDefault(), other.Name, verb.ToUpperInvariant(), template, first.Name));
                    }
                }
            });
        });
    }

    // "api/v1/users/{id}" and "/api/v1/Users/{userId:int}" are one route to ASP.NET.
    private static string Normalized(string template) =>
        RouteValue.Replace(template.Trim('/'), "{}").ToLowerInvariant();

    // Null when they agree; otherwise what's wrong, as the end of the message's sentence.
    private static string? RouteValueProblem(INamedTypeSymbol type, string template, INamedTypeSymbol fromRoute)
    {
        string[] values = RouteValue.Matches(template).Cast<Match>().Select(match => match.Groups["name"].Value).ToArray();
        string[] members = RouteMembers(type, fromRoute).ToArray();

        string[] unbound = values.Where(value => !members.Contains(value, StringComparer.OrdinalIgnoreCase)).ToArray();
        string[] unrouted = members.Where(member => !values.Contains(member, StringComparer.OrdinalIgnoreCase)).ToArray();

        List<string> problems = [];

        if (unbound.Length > 0)
            problems.Add($"no [FromRoute] member takes {string.Join(", ", unbound.Select(value => $"{{{value}}}"))}");

        if (unrouted.Length > 0)
            problems.Add($"the route has no value for [FromRoute] {string.Join(", ", unrouted)}");

        return problems.Count == 0 ? null : string.Join(", and ", problems);
    }

    // The names [FromRoute] members bind: the parameters of each public constructor (a record's positional members) and
    // the properties, here or on a base type, each by its [FromRoute(Name = ...)] when it has one.
    private static IEnumerable<string> RouteMembers(INamedTypeSymbol type, INamedTypeSymbol fromRoute)
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);

        foreach (IMethodSymbol constructor in type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public))
        {
            foreach (IParameterSymbol parameter in constructor.Parameters)
            {
                if (BoundName(parameter.GetAttributes(), parameter.Name, fromRoute) is { } name)
                    names.Add(name);
            }
        }

        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            foreach (IPropertySymbol property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (BoundName(property.GetAttributes(), property.Name, fromRoute) is { } name)
                    names.Add(name);
            }
        }

        return names;
    }

    private static string? BoundName(ImmutableArray<AttributeData> attributes, string memberName, INamedTypeSymbol fromRoute)
    {
        AttributeData? attribute = attributes.FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, fromRoute));

        if (attribute is null)
            return null;

        return attribute.NamedArguments.FirstOrDefault(named => named.Key == "Name").Value.Value as string ?? memberName;
    }

    // The interface is the app's own, declared in its root namespace, which every feature's namespace is inside: look in
    // the request's namespace and each one around it. An app that declares none makes no promises, and isn't checked.
    private static bool MissesPromises(INamedTypeSymbol type, Compilation compilation)
    {
        INamedTypeSymbol? promises = null;

        for (INamespaceSymbol? scope = type.ContainingNamespace; scope is not null && promises is null; scope = scope.ContainingNamespace)
        {
            string prefix = scope.IsGlobalNamespace ? "" : scope.ToDisplayString() + ".";
            promises = compilation.GetTypeByMetadataName(prefix + PromisesInterface);
        }

        if (promises is null)
            return false;

        INamedTypeSymbol ownPromises = promises.Construct(type);

        return !type.AllInterfaces.Contains(ownPromises, SymbolEqualityComparer.Default);
    }
}
