using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Generator;

internal static class Diagnostics
{
    private static readonly DiagnosticDescriptor MissingRoute = new(
        id: "ELG001",
        title: "Request type has no route attribute",
        messageFormat: "'{0}' is an HTTP request but has no [Query], [CreateCommand], [ActionCommand], [UpdateCommand], [PatchCommand] or [DeleteCommand] attribute, so no endpoint would be mapped for it",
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
        messageFormat: "'{0}' isn't in the compilation, so code generated for it would be skipped. If it was renamed or moved, update WellKnownNames in VerticalSlice.Generator/TypeFacts.cs.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor FlagOnControlPlane = new(
        id: "ELG020",
        title: "Control-plane request is behind a feature flag",
        messageFormat: "'{0}' is an IControlPlaneRequest but has [FeatureFlag(\"{1}\")]. Signing in, refreshing a token and managing flags must work whatever the flags say, or switching one off could lock out the people who'd switch it back on. Remove the attribute.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidFeatureKey = new(
        id: "ELG021",
        title: "Feature flag key isn't in the key format",
        messageFormat: "'{0}' has the feature key \"{1}\". A key is letters, digits, '_' and '-', in segments joined by dots, each starting with a letter, such as \"Todos.Create\", and at most 256 characters.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor ConflictingFeatureFlag = new(
        id: "ELG022",
        title: "Requests sharing a feature key disagree about it",
        messageFormat: "'{0}' declares the feature key \"{1}\" with a different {2} from '{3}'. Requests may share a key, so one flag switches them together, but they must declare the same kind, group and description. Use the same values, or a different key.",
        category: "VerticalSlice.Registrations",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    // The Feature table's Name column holds 256 characters.
    private static readonly Regex FeatureKeyFormat = new(@"^[A-Za-z][A-Za-z0-9_-]*(\.[A-Za-z][A-Za-z0-9_-]*)*$");

    private const int FeatureKeyMaxLength = 256;

        public static void ReportMissingWellKnownTypes(SourceProductionContext context, EquatableArray<string> missing)
    {
        foreach (string name in missing)
            context.ReportDiagnostic(Diagnostic.Create(MissingWellKnownType, Location.None, name));
    }

    public static void Report(SourceProductionContext context, PipelineModel model)
    {
        foreach (HandlerCountFacts problem in model.HandlerCounts)
            context.ReportDiagnostic(Diagnostic.Create(HandlerCount, problem.Location.ToLocation(), problem.Request, problem.Count));

        foreach (ConfiguredStepFacts step in model.InvalidSteps)
            context.ReportDiagnostic(Diagnostic.Create(InvalidStep, Location.None, step.Step, step.Reason));
    }

    public static void Report(SourceProductionContext context, TypeFacts[] types)
    {
        foreach (TypeFacts type in types)
        {
            if (type.Route is null && NeedsRoute(type))
                Add(context, MissingRoute, type);

            if (type.Route is not null && !type.IsExported)
                Add(context, RouteOnNonPublicType, type);

            if (CannotBeRegistered(type))
                Add(context, CannotRegister, type);

            foreach (string reason in UnsupportedReasons(type))
                context.ReportDiagnostic(Diagnostic.Create(Unsupported, type.Location.ToLocation(), type.ClrFullName, reason));
        }

        ReportFeatureFlags(context, types);
    }

    private static void ReportFeatureFlags(SourceProductionContext context, TypeFacts[] types)
    {
        TypeFacts[] flagged = types.Where(type => type.Feature is not null).ToArray();

        foreach (TypeFacts type in flagged)
        {
            string key = type.Feature!.Key;

            if (type.Implementing(WellKnownNames.ControlPlaneRequest).Any())
                context.ReportDiagnostic(Diagnostic.Create(FlagOnControlPlane, type.Location.ToLocation(), type.ClrFullName, key));

            if (key.Length > FeatureKeyMaxLength || !FeatureKeyFormat.IsMatch(key))
                context.ReportDiagnostic(Diagnostic.Create(InvalidFeatureKey, type.Location.ToLocation(), type.ClrFullName, key));
        }

        // Types arrive in ordinal order, so the first of each key is the same on every build, and so is each report.
        foreach (IGrouping<string, TypeFacts> sharing in flagged.GroupBy(type => type.Feature!.Key))
        {
            TypeFacts first = sharing.First();

            foreach (TypeFacts other in sharing.Skip(1))
            {
                string? difference =
                    other.Feature!.Kind != first.Feature!.Kind ? "kind"
                    : other.Feature.Group != first.Feature.Group ? "group"
                    : other.Feature.Description != first.Feature.Description ? "description"
                    : null;

                if (difference is not null)
                    context.ReportDiagnostic(Diagnostic.Create(ConflictingFeatureFlag, other.Location.ToLocation(), other.ClrFullName, sharing.Key, difference, first.ClrFullName));
            }
        }
    }

    // Public classes of an HTTP-only shape (a paged list request) must have a route. Internal ones stay exempt because
    // they can be sent in-process through their pipeline without being endpoints. Structs stay exempt because route
    // attributes can only go on classes.
    private static bool NeedsRoute(TypeFacts type) =>
        type is { IsClass: true, IsConcrete: true, IsExported: true } && type.Implementing(WellKnownNames.HttpRequestInterfaces).Any();

    // Follows each old scanner's own rules, so that types they never looked at aren't flagged:
    // DTO mappings only covered exported types, and EF, [Options] and request handlers skipped open generics.
    private static bool CannotBeRegistered(TypeFacts type)
    {
        if (!type.IsConcrete)
            return false;

        bool isEntityConfiguration = type.Implementing(WellKnownNames.EntityConfiguration).Any() && type.HasParameterlessConstructor;

        bool scannedWhateverItsAccessibility = isEntityConfiguration
            || type.OptionsSection is not null
            || type.IsAutoMapperProfile
            || type.Implementing(
                WellKnownNames.RequestHandler2, WellKnownNames.NotificationHandler,
                WellKnownNames.ExceptionHandler, WellKnownNames.CacheKeyBuilder,
                WellKnownNames.Request).Any();

        if (scannedWhateverItsAccessibility && !type.IsReferenceable)
            return true;

        bool scannedWhenOpenGeneric = type.Implementing(
            WellKnownNames.NotificationHandler, WellKnownNames.ExceptionHandler, WellKnownNames.CacheKeyBuilder,
            WellKnownNames.Request).Any();

        if (scannedWhenOpenGeneric && type.IsOpenGeneric)
            return true;

        return isEntityConfiguration && !type.IsOpenGeneric && !type.HasAccessibleParameterlessConstructor;
    }

    private static IEnumerable<string> UnsupportedReasons(TypeFacts type)
    {
        // A routed type that isn't an IRequest<TResponse> must have one handler answering with an Outcome<...>.
        // That needs every handler in view, so PipelineModel checks it and reports ELG006.

        if (type.Route is { Template: "" })
            yield return "has a route attribute, but its route couldn't be read from a constructor argument named 'route'.";

        if (type.HasAutoMapAttribute || type.Implementing(WellKnownNames.AutoMapperHelpers).Any())
            yield return "relies on AutoMapper's assembly scan, which is no longer used. Register it by hand, or teach the generator about it.";

        bool handlesBroadType = !type.IsOpenGeneric && type.IsConcrete && type
            .Implementing(WellKnownNames.NotificationHandler)
            .Any(handler => !handler.FirstArgumentIsSealed);

        if (handlesBroadType)
            yield return "handles an event type that can be derived from. The generated publisher only runs handlers of an event's exact type. Handle a sealed type instead.";
    }

    private static void Add(SourceProductionContext context, DiagnosticDescriptor descriptor, TypeFacts type) =>
        context.ReportDiagnostic(Diagnostic.Create(descriptor, type.Location.ToLocation(), type.ClrFullName));
}
