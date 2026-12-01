using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Api.Generator;

/// <summary>One request's generated pipeline: its handler wrapped in the steps that apply to it, outermost first.</summary>
internal sealed record PipelineFacts(string ClassName, string Request, string Response, string Handler, EquatableArray<string> Steps);

/// <summary>A domain event and every handler of it.</summary>
internal sealed record EventFacts(string Event, EquatableArray<string> Handlers);

/// <summary>A request that doesn't have exactly one handler.</summary>
internal sealed record HandlerCountFacts(string Request, int Count, LocationFacts Location);

/// <summary>A type listed in [EndpointFilters] or [PipelineSteps] that can't be used there.</summary>
internal sealed record ConfiguredStepFacts(string Step, string Reason);

/// <summary>
/// What replaces MediatR's runtime dispatch. Needs symbols, for generic constraints and for which
/// closed interfaces the project implements, so it's built from the compilation rather than TypeFacts.
/// </summary>
internal sealed record PipelineModel(
    EquatableArray<PipelineFacts> Pipelines,
    EquatableArray<string> OpenSteps,
    EquatableArray<EventFacts> Events,
    EquatableArray<HandlerCountFacts> HandlerCounts,
    EquatableArray<ConfiguredStepFacts> InvalidSteps)
{
    private const string RequestName = WellKnownNames.Request;
    private const string RequestHandlerName = WellKnownNames.RequestHandler2;
    private const string NotificationHandlerName = WellKnownNames.NotificationHandler;
    private const string PipelineStepName = WellKnownNames.PipelineStep2;
    private const string EndpointFilterName = "Microsoft.AspNetCore.Http.IEndpointFilter";

    private static readonly SymbolDisplayFormat Format = SymbolDisplayFormat.FullyQualifiedFormat;

    public static PipelineModel Build(Compilation compilation, CancellationToken cancellationToken)
    {
        var request = compilation.GetTypeByMetadataName(RequestName);
        var requestHandler = compilation.GetTypeByMetadataName(RequestHandlerName);
        var notificationHandler = compilation.GetTypeByMetadataName(NotificationHandlerName);

        if (request is null || requestHandler is null || notificationHandler is null)
            return new PipelineModel(default, default, default, default, default);

        var applicability = new StepApplicability(compilation);
        var invalid = new List<ConfiguredStepFacts>();
        var steps = Validated(applicability.ReadConfigured(StepApplicability.PipelineStepsAttribute), 2, compilation.GetTypeByMetadataName(PipelineStepName), invalid);
        Validated(applicability.ReadConfigured(StepApplicability.EndpointFiltersAttribute), 1, compilation.GetTypeByMetadataName(EndpointFilterName), invalid);

        // Ordinal, so the output is the same on every machine.
        var types = StepApplicability.AllTypes(compilation.Assembly.GlobalNamespace)
            .Where(type => type is { IsAbstract: false, IsStatic: false, IsGenericType: false, TypeKind: TypeKind.Class or TypeKind.Struct })
            .Where(IsReferenceable)
            .OrderBy(type => type.ToDisplayString(Format), StringComparer.Ordinal)
            .ToArray();

        var handlersByRequest = new Dictionary<ITypeSymbol, List<INamedTypeSymbol>>(SymbolEqualityComparer.Default);
        var handlersByEvent = new Dictionary<ITypeSymbol, List<INamedTypeSymbol>>(SymbolEqualityComparer.Default);

        foreach (var type in types)
        {
            cancellationToken.ThrowIfCancellationRequested();

            foreach (var implemented in type.AllInterfaces)
            {
                if (SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, requestHandler))
                    Add(handlersByRequest, implemented.TypeArguments[0], type);
                else if (SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, notificationHandler))
                    Add(handlersByEvent, implemented.TypeArguments[0], type);
            }
        }

        var requests = types
            .Select(type => (Type: type, Declared: type.AllInterfaces.FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, request))))
            .Where(item => item.Declared is not null)
            .ToArray();

        var takenNames = new HashSet<string>(StringComparer.Ordinal);
        var pipelines = new List<PipelineFacts>();
        var handlerCounts = new List<HandlerCountFacts>();

        foreach (var (type, declared) in requests)
        {
            var response = declared!.TypeArguments[0];
            var handlers = handlersByRequest.TryGetValue(type, out var found) ? found : [];

            if (handlers.Count != 1)
            {
                handlerCounts.Add(new HandlerCountFacts(type.ToDisplayString(), handlers.Count, LocationFacts.From(type.Locations.FirstOrDefault() ?? Location.None)));
                continue;
            }

            var closedSteps = steps
                .Where(step => applicability.AppliesTo(step, type, response))
                .Select(step => step.Construct(type, response).ToDisplayString(Format))
                .ToArray();

            pipelines.Add(new PipelineFacts(
                UniqueName(type, takenNames),
                type.ToDisplayString(Format),
                response.ToDisplayString(Format),
                handlers[0].ToDisplayString(Format),
                new EquatableArray<string>(closedSteps)));
        }

        var events = handlersByEvent
            .Select(pair => new EventFacts(
                pair.Key.ToDisplayString(Format),
                new EquatableArray<string>(pair.Value.Select(handler => handler.ToDisplayString(Format)).ToArray())))
            .OrderBy(facts => facts.Event, StringComparer.Ordinal)
            .ToArray();

        return new PipelineModel(
            new EquatableArray<PipelineFacts>(pipelines.ToArray()),
            new EquatableArray<string>(steps.Select(step => step.ConstructUnboundGenericType().ToDisplayString(Format)).ToArray()),
            new EquatableArray<EventFacts>(events),
            new EquatableArray<HandlerCountFacts>(handlerCounts.ToArray()),
            new EquatableArray<ConfiguredStepFacts>(invalid.ToArray()));
    }

    private static INamedTypeSymbol[] Validated(IEnumerable<INamedTypeSymbol> configured, int arity, INamedTypeSymbol? required, List<ConfiguredStepFacts> invalid)
    {
        var valid = new List<INamedTypeSymbol>();

        foreach (var step in configured)
        {
            var implementsRequired = required is not null && step.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, required));

            if (step.TypeParameters.Length != arity || step.IsAbstract || !implementsRequired || !IsReferenceable(step))
                invalid.Add(new ConfiguredStepFacts(step.ToDisplayString(), $"must be an accessible, non-abstract open generic with {arity} type parameter(s) that implements {required?.ToDisplayString() ?? "the required interface"}"));
            else
                valid.Add(step);
        }

        return valid.ToArray();
    }

    private static void Add(Dictionary<ITypeSymbol, List<INamedTypeSymbol>> map, ITypeSymbol key, INamedTypeSymbol value)
    {
        if (!map.TryGetValue(key, out var list))
            map[key] = list = [];

        list.Add(value);
    }

    private static bool IsReferenceable(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.IsFileLocal || current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
                return false;
        }

        return true;
    }

    // TodoCompleteCommandPipeline, unless two requests share a name, then the namespace disambiguates.
    private static string UniqueName(INamedTypeSymbol request, HashSet<string> taken)
    {
        var name = $"{request.Name}Pipeline";

        if (taken.Add(name))
            return name;

        name = request.ToDisplayString().Replace('.', '_').Replace('+', '_') + "Pipeline";
        taken.Add(name);

        return name;
    }
}

internal static class PipelinesEmitter
{
    public static string Emit(PipelineModel model)
    {
        var source = new StringBuilder();

        source.AppendLine("""
            // <auto-generated/>
            #nullable enable

            using Microsoft.Extensions.DependencyInjection;
            using Microsoft.Extensions.DependencyInjection.Extensions;
            using Microsoft.Extensions.Logging;

            namespace VerticalSlice.Api.Generated
            {
            """);

        foreach (var pipeline in model.Pipelines)
            EmitPipeline(source, pipeline);

        EmitEventPublisher(source, model.Events.ToArray());

        source.AppendLine("""
            }

            namespace VerticalSlice.Api
            {
                internal static class GeneratedPipelineRegistrations
                {
                    /// <summary>Request pipelines and handlers, pipeline steps, event handlers and the event publisher.</summary>
                    public static IServiceCollection AddGeneratedPipelines(this IServiceCollection services)
                    {
            """);

        foreach (var pipeline in model.Pipelines)
        {
            source.AppendLine($"            services.TryAddTransient<{pipeline.Handler}>();");
            source.AppendLine($"            services.TryAddTransient<global::VerticalSlice.Api.IRequestPipeline<{pipeline.Request}, {pipeline.Response}>, global::VerticalSlice.Api.Generated.{pipeline.ClassName}>();");
        }

        foreach (var step in model.OpenSteps)
            source.AppendLine($"            services.TryAdd(ServiceDescriptor.Transient(typeof({step}), typeof({step})));");

        // Every handler of an event runs, so these are added, not tried.
        foreach (var @event in model.Events)
        {
            foreach (var handler in @event.Handlers)
                source.AppendLine($"            services.AddTransient<global::VerticalSlice.Api.INotificationHandler<{@event.Event}>, {handler}>();");
        }

        source.AppendLine("""
                        services.TryAddSingleton<global::VerticalSlice.Api.IEventPublisher, global::VerticalSlice.Api.Generated.GeneratedEventPublisher>();

                        return services;
                    }
                }
            }
            """);

        return source.ToString();
    }

    private static void EmitPipeline(StringBuilder source, PipelineFacts pipeline)
    {
        var steps = pipeline.Steps.ToArray();
        var parameters = new[] { $"{pipeline.Handler} handler" }
            .Concat(steps.Select((step, i) => $"{step} step{i}"));

        source.AppendLine($"    internal sealed class {pipeline.ClassName}({string.Join(", ", parameters)})");
        source.AppendLine($"        : global::VerticalSlice.Api.IRequestPipeline<{pipeline.Request}, {pipeline.Response}>");
        source.AppendLine("    {");
        source.AppendLine($"        public global::System.Threading.Tasks.Task<{pipeline.Response}> SendAsync({pipeline.Request} request, global::System.Threading.CancellationToken cancellationToken) =>");
        source.AppendLine($"            {Call(steps.Length, 0, "cancellationToken")};");
        source.AppendLine("    }");
        source.AppendLine();
    }

    // step0.HandleAsync(request, token0 => step1.HandleAsync(request, token1 => handler.HandleAsync(request, token1), token0), cancellationToken)
    private static string Call(int stepCount, int index, string token) =>
        index == stepCount
            ? $"handler.HandleAsync(request, {token})"
            : $"step{index}.HandleAsync(request, token{index} => {Call(stepCount, index + 1, $"token{index}")}, {token})";

    private static void EmitEventPublisher(StringBuilder source, EventFacts[] events)
    {
        source.AppendLine("""
                /// <summary>
                /// Runs an event's handlers in parallel on a background task with its own scope, so they don't share
                /// the request's DbContext, and returns at once. Failures are logged, never thrown to the caller.
                /// </summary>
                internal sealed class GeneratedEventPublisher(
                        ILogger<GeneratedEventPublisher> logger,
                        IServiceScopeFactory scopeFactory
                    ) : global::VerticalSlice.Api.IEventPublisher
                {
                    public global::System.Threading.Tasks.Task Publish(global::VerticalSlice.Api.INotification notification, global::System.Threading.CancellationToken cancellationToken)
                    {
                        _ = global::System.Threading.Tasks.Task.Run(async () =>
                        {
                            await using var scope = scopeFactory.CreateAsyncScope();

                            try
                            {
                                // The request may finish first, so its token isn't passed on.
                                var token = global::System.Threading.CancellationToken.None;

                                switch (notification)
                                {
            """);

        foreach (var @event in events)
        {
            source.AppendLine($"                        case {@event.Event} e:");
            source.AppendLine($"                            await global::System.Threading.Tasks.Task.WhenAll(global::System.Linq.Enumerable.Select(scope.ServiceProvider.GetServices<global::VerticalSlice.Api.INotificationHandler<{@event.Event}>>(), handler => handler.Handle(e, token)));");
            source.AppendLine("                            break;");
        }

        source.AppendLine("""
                                    default:
                                        logger.LogWarning("No handlers found for notification {NotificationType}", notification.GetType().Name);
                                        break;
                                }
                            }
                            catch (global::System.Exception ex)
                            {
                                logger.LogError(ex, "An exception occurred publishing notification {NotificationType} in background", notification.GetType().Name);
                            }
                        }, global::System.Threading.CancellationToken.None);

                        return global::System.Threading.Tasks.Task.CompletedTask;
                    }
                }
            """);
    }
}
