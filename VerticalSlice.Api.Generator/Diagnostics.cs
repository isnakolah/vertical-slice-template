using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Api.Generator;

internal static class Diagnostics
{
    private static readonly DiagnosticDescriptor MissingRoute = new(
        id: "ELG001",
        title: "Request type has no route attribute",
        messageFormat: "'{0}' is an HTTP request but has no [Query], [CreateCommand], [UpdateCommand] or [DeleteCommand] attribute, so no endpoint would be mapped for it",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor RouteOnNonPublicType = new(
        id: "ELG002",
        title: "Route attribute on a non-public type",
        messageFormat: "'{0}' has a route attribute but isn't public, so no endpoint is mapped for it",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor CannotRegister = new(
        id: "ELG003",
        title: "Type can't be registered from generated code",
        messageFormat: "'{0}' must be registered, but generated code can't reference it. It can't be file-local, private, protected or an open generic, and its parameterless constructor must be accessible.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor Unsupported = new(
        id: "ELG004",
        title: "Type isn't supported by generated registration",
        messageFormat: "'{0}' {1}",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor HandlerCount = new(
        id: "ELG006",
        title: "Request doesn't have exactly one handler",
        messageFormat: "'{0}' has {1} handlers. Exactly one IRequestHandler<{0}, TResponse> must exist, so its pipeline knows what to call.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidStep = new(
        id: "ELG007",
        title: "Configured filter or pipeline step can't be used",
        messageFormat: "'{0}' is listed in [EndpointFilters] or [PipelineSteps] but {1}",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingWellKnownType = new(
        id: "ELG008",
        title: "A type the generator looks for by name doesn't exist",
        messageFormat: "'{0}' isn't in the compilation, so code generated for it would be skipped. If it was renamed or moved, update WellKnownNames in VerticalSlice.Api.Generator/TypeFacts.cs.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static void ReportMissingWellKnownTypes(SourceProductionContext context, EquatableArray<string> missing)
    {
        foreach (var name in missing)
            context.ReportDiagnostic(Diagnostic.Create(MissingWellKnownType, Location.None, name));
    }

    public static void Report(SourceProductionContext context, PipelineModel model)
    {
        foreach (var problem in model.HandlerCounts)
            context.ReportDiagnostic(Diagnostic.Create(HandlerCount, problem.Location.ToLocation(), problem.Request, problem.Count));

        foreach (var step in model.InvalidSteps)
            context.ReportDiagnostic(Diagnostic.Create(InvalidStep, Location.None, step.Step, step.Reason));
    }

    public static void Report(SourceProductionContext context, TypeFacts[] types)
    {
        foreach (var type in types)
        {
            if (type.Route is null && NeedsRoute(type))
                Add(context, MissingRoute, type);

            if (type.Route is not null && !type.IsExported)
                Add(context, RouteOnNonPublicType, type);

            if (CannotBeRegistered(type))
                Add(context, CannotRegister, type);

            foreach (var reason in UnsupportedReasons(type))
                context.ReportDiagnostic(Diagnostic.Create(Unsupported, type.Location.ToLocation(), type.ClrFullName, reason));
        }
    }

    // Non-generic IHttpRequest was always checked at startup, whatever the accessibility. Public
    // classes of any request shape are now checked too. Internal ones stay exempt because they can
    // be sent in-process through their pipeline without being endpoints, as SoloUserCreateCommand is. Structs of the
    // other shapes stay exempt because route attributes can only go on classes.
    private static bool NeedsRoute(TypeFacts type) =>
        type.Implementing(WellKnownNames.HttpRequest).Any()
        || type is { IsClass: true, IsConcrete: true, IsExported: true } && type.Implementing(WellKnownNames.HttpRequestInterfaces).Any();

    // Follows each old scanner's own rules, so that types they never looked at aren't flagged:
    // validators and DTO mappings only covered exported types, and FluentValidation, EF, [Options]
    // and request handlers skipped open generics.
    private static bool CannotBeRegistered(TypeFacts type)
    {
        if (!type.IsConcrete)
            return false;

        var isEntityConfiguration = type.Implementing(WellKnownNames.EntityConfiguration).Any() && type.HasParameterlessConstructor;

        var scannedWhateverItsAccessibility = isEntityConfiguration
            || type.OptionsSection is not null
            || type.IsAutoMapperProfile
            || type.Implementing(
                WellKnownNames.RequestHandler2, WellKnownNames.NotificationHandler,
                WellKnownNames.ExceptionHandler, WellKnownNames.CacheKeyBuilder,
                WellKnownNames.Request, WellKnownNames.HttpRequest1).Any();

        if (scannedWhateverItsAccessibility && !type.IsReferenceable)
            return true;

        var scannedWhenOpenGeneric = type.Implementing(
            WellKnownNames.NotificationHandler, WellKnownNames.ExceptionHandler, WellKnownNames.CacheKeyBuilder,
            WellKnownNames.Request, WellKnownNames.HttpRequest1).Any();

        if (scannedWhenOpenGeneric && type.IsOpenGeneric)
            return true;

        return isEntityConfiguration && !type.IsOpenGeneric && !type.HasAccessibleParameterlessConstructor;
    }

    private static IEnumerable<string> UnsupportedReasons(TypeFacts type)
    {
        if (type.Route is not null && !type.Implementing(WellKnownNames.Request).Any())
            yield return "has a route attribute but isn't an IRequest<TResponse>, so no pipeline exists for its endpoint to call.";

        if (type.Route is { Template: "" })
            yield return "has a route attribute, but its route couldn't be read from a constructor argument named 'route'.";

        if (type.HasAutoMapAttribute || type.Implementing(WellKnownNames.AutoMapperHelpers).Any())
            yield return "relies on AutoMapper's assembly scan, which is no longer used. Register it by hand, or teach the generator about it.";

        var handlesBroadType = !type.IsOpenGeneric && type.IsConcrete && type
            .Implementing(WellKnownNames.NotificationHandler)
            .Any(handler => !handler.FirstArgumentIsSealed);

        if (handlesBroadType)
            yield return "handles an event type that can be derived from. The generated publisher only runs handlers of an event's exact type. Handle a sealed type instead.";
    }

    private static void Add(SourceProductionContext context, DiagnosticDescriptor descriptor, TypeFacts type) =>
        context.ReportDiagnostic(Diagnostic.Create(descriptor, type.Location.ToLocation(), type.ClrFullName));
}
