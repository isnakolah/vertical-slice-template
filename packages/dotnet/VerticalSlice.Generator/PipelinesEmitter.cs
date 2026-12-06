using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Generator;

/// <summary>One request's generated pipeline: its handler wrapped in the steps that apply to it, outermost first.</summary>
/// <param name="RequestName">The request's simple name, for its <c>{Request}Outcome</c> alias.</param>
internal sealed record PipelineFacts(string ClassName, string Request, string Response, string Handler, EquatableArray<string> Steps, string RequestName = "");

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
        INamedTypeSymbol? request = compilation.GetTypeByMetadataName(RequestName);
        INamedTypeSymbol? requestHandler = compilation.GetTypeByMetadataName(RequestHandlerName);
        INamedTypeSymbol? notificationHandler = compilation.GetTypeByMetadataName(NotificationHandlerName);

        if (request is null || requestHandler is null || notificationHandler is null)
            return new PipelineModel(default, default, default, default, default);

        StepApplicability applicability = new StepApplicability(compilation);
        List<ConfiguredStepFacts> invalid = new List<ConfiguredStepFacts>();
        INamedTypeSymbol[] steps = Validated(applicability.ReadConfigured(StepApplicability.PipelineStepsAttribute), 2, compilation.GetTypeByMetadataName(PipelineStepName), invalid);
        Validated(applicability.ReadConfigured(StepApplicability.EndpointFiltersAttribute), 1, compilation.GetTypeByMetadataName(EndpointFilterName), invalid);

        // Ordinal, so the output is the same on every machine.
        INamedTypeSymbol[] types = StepApplicability.AllTypes(compilation.Assembly.GlobalNamespace)
            .Where(type => type is { IsAbstract: false, IsStatic: false, IsGenericType: false, TypeKind: TypeKind.Class or TypeKind.Struct })
            .Where(IsReferenceable)
            .OrderBy(type => type.ToDisplayString(Format), StringComparer.Ordinal)
            .ToArray();

        Dictionary<ITypeSymbol, List<(INamedTypeSymbol Handler, ITypeSymbol Response)>> handlersByRequest = new Dictionary<ITypeSymbol, List<(INamedTypeSymbol Handler, ITypeSymbol Response)>>(SymbolEqualityComparer.Default);
        Dictionary<ITypeSymbol, List<INamedTypeSymbol>> handlersByEvent = new Dictionary<ITypeSymbol, List<INamedTypeSymbol>>(SymbolEqualityComparer.Default);

        foreach (INamedTypeSymbol? type in types)
        {
            cancellationToken.ThrowIfCancellationRequested();

            foreach (INamedTypeSymbol implemented in type.AllInterfaces)
            {
                if (SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, requestHandler))
                    Add(handlersByRequest, implemented.TypeArguments[0], (type, implemented.TypeArguments[1]));
                else if (SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, notificationHandler))
                    Add(handlersByEvent, implemented.TypeArguments[0], type);
            }
        }

        // A request either declares its response (IRequest<TResponse>), or is a plain record whose one handler
        // declares an Outcome<...>: the handler is then the single source of truth. A routed type has to be one or
        // the other, or its endpoint has no pipeline to call.
        (INamedTypeSymbol Type, ITypeSymbol? Declared)[] requests = types
            .Select(type => (Type: type, Declared: type.AllInterfaces.FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, request))?.TypeArguments[0]))
            .Where(item => item.Declared is not null
                           || TypeFactsExtractor.HasRoute(item.Type)
                           || (handlersByRequest.TryGetValue(item.Type, out List<(INamedTypeSymbol Handler, ITypeSymbol Response)>? answered) && answered.Any(h => ErrorTypes.IsOutcome(h.Response))))
            .ToArray();

        HashSet<string> takenNames = new HashSet<string>(StringComparer.Ordinal);
        List<PipelineFacts> pipelines = new List<PipelineFacts>();
        List<HandlerCountFacts> handlerCounts = new List<HandlerCountFacts>();

        foreach ((INamedTypeSymbol? type, ITypeSymbol? declared) in requests)
        {
            List<(INamedTypeSymbol Handler, ITypeSymbol Response)> all = handlersByRequest.TryGetValue(type, out List<(INamedTypeSymbol Handler, ITypeSymbol Response)>? found) ? found : [];

            // Declared: only handlers answering with that response count. Plain: only handlers answering with an Outcome.
            (INamedTypeSymbol Handler, ITypeSymbol Response)[] handlers = all
                .Where(h => declared is not null ? SymbolEqualityComparer.Default.Equals(h.Response, declared) : ErrorTypes.IsOutcome(h.Response))
                .ToArray();

            if (handlers.Length != 1)
            {
                handlerCounts.Add(new HandlerCountFacts(type.ToDisplayString(), handlers.Length, LocationFacts.From(type.Locations.FirstOrDefault() ?? Location.None)));
                continue;
            }

            ITypeSymbol response = declared ?? handlers[0].Response;

            string[] closedSteps = steps
                .Where(step => applicability.AppliesTo(step, type, response))
                .Select(step => step.Construct(type, response).ToDisplayString(Format))
                .ToArray();

            pipelines.Add(new PipelineFacts(
                UniqueName(type, takenNames),
                type.ToDisplayString(Format),
                response.ToDisplayString(Format),
                handlers[0].Handler.ToDisplayString(Format),
                new EquatableArray<string>(closedSteps),
                type.Name));
        }

        EventFacts[] events = handlersByEvent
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
        List<INamedTypeSymbol> valid = new List<INamedTypeSymbol>();

        foreach (INamedTypeSymbol step in configured)
        {
            bool implementsRequired = required is not null && step.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, required));

            if (step.TypeParameters.Length != arity || step.IsAbstract || !implementsRequired || !IsReferenceable(step))
                invalid.Add(new ConfiguredStepFacts(step.ToDisplayString(), $"must be an accessible, non-abstract open generic with {arity} type parameter(s) that implements {required?.ToDisplayString() ?? "the required interface"}"));
            else
                valid.Add(step);
        }

        return valid.ToArray();
    }

    private static void Add<T>(Dictionary<ITypeSymbol, List<T>> map, ITypeSymbol key, T value)
    {
        if (!map.TryGetValue(key, out List<T>? list))
            map[key] = list = [];

        list.Add(value);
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

    // TodoCompleteCommandPipeline, unless two requests share a name, then the namespace disambiguates.
    private static string UniqueName(INamedTypeSymbol request, HashSet<string> taken)
    {
        string name = $"{request.Name}Pipeline";

        if (taken.Add(name))
            return name;

        name = request.ToDisplayString().Replace('.', '_').Replace('+', '_') + "Pipeline";
        taken.Add(name);

        return name;
    }
}

internal static class PipelinesEmitter
{
    /// <summary>
    /// <c>global using {Request}Outcome = Outcome&lt;...&gt;;</c> for each request answered by an outcome, for callers
    /// that don't want to spell the error list: the endpoint, in-process senders, tests. The list itself is written once,
    /// in the handler's declaration, which therefore can't use its own alias. A request name used twice gets no alias.
    /// </summary>
    public static string EmitOutcomeAliases(PipelineModel model)
    {
        StringBuilder source = new StringBuilder();
        source.Append("// <auto-generated/>\n");
        source.Append("// One alias per request answered by an Outcome<...>, named after the request. The error list is declared once, on its handler.\n");

        IOrderedEnumerable<PipelineFacts> outcomes = model.Pipelines
            .Where(pipeline => ErrorTypes.IsOutcomeDisplay(pipeline.Response))
            .GroupBy(pipeline => pipeline.RequestName, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .Select(group => group.Single())
            .OrderBy(pipeline => pipeline.RequestName, StringComparer.Ordinal);

        foreach (PipelineFacts? pipeline in outcomes)
            source.Append($"global using {pipeline.RequestName}Outcome = {pipeline.Response};\n");

        return source.ToString();
    }

    public static string Emit(PipelineModel model)
    {
        StringBuilder source = new StringBuilder();

        source.AppendLine("""
            // <auto-generated/>
            #nullable enable

            using Microsoft.Extensions.DependencyInjection;
            using Microsoft.Extensions.DependencyInjection.Extensions;
            using Microsoft.Extensions.Logging;

            namespace __AppNamespace__.Generated
            {
            """);

        foreach (PipelineFacts pipeline in model.Pipelines)
            EmitPipeline(source, pipeline);

        EmitEventPublisher(source, model.Events.ToArray());

        source.AppendLine("""
            }

            namespace __AppNamespace__
            {
                internal static class GeneratedPipelineRegistrations
                {
                    extension(IServiceCollection services)
                    {
                        /// <summary>Request pipelines and handlers, pipeline steps, event handlers and the event publisher.</summary>
                        public IServiceCollection AddGeneratedPipelines()
                        {
            """);

        foreach (PipelineFacts pipeline in model.Pipelines)
        {
            source.AppendLine($"                services.TryAddTransient<{pipeline.Handler}>();");
            source.AppendLine($"                services.TryAddTransient<global::VerticalSlice.Kernel.IRequestPipeline<{pipeline.Request}, {pipeline.Response}>, global::__AppNamespace__.Generated.{pipeline.ClassName}>();");
        }

        foreach (string step in model.OpenSteps)
            source.AppendLine($"                services.TryAdd(ServiceDescriptor.Transient(typeof({step}), typeof({step})));");

        // Every handler of an event runs, so these are added, not tried.
        foreach (EventFacts @event in model.Events)
        {
            foreach (string handler in @event.Handlers)
                source.AppendLine($"                services.AddTransient<global::VerticalSlice.Kernel.INotificationHandler<{@event.Event}>, {handler}>();");
        }

        source.AppendLine("""
                            services.TryAddSingleton<global::VerticalSlice.Kernel.IEventPublisher, global::__AppNamespace__.Generated.GeneratedEventPublisher>();

                            return services;
                        }
                    }
                }
            }
            """);

        return source.ToString();
    }

    private static void EmitPipeline(StringBuilder source, PipelineFacts pipeline)
    {
        string[] steps = pipeline.Steps.ToArray();
        IEnumerable<string> parameters = new[] { $"{pipeline.Handler} handler" }
            .Concat(steps.Select((step, i) => $"{step} step{i}"));

        source.AppendLine($"    internal sealed class {pipeline.ClassName}({string.Join(", ", parameters)})");
        source.AppendLine($"        : global::VerticalSlice.Kernel.IRequestPipeline<{pipeline.Request}, {pipeline.Response}>");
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
                    ) : global::VerticalSlice.Kernel.IEventPublisher
                {
                    public global::System.Threading.Tasks.Task Publish(global::VerticalSlice.Kernel.INotification notification, global::System.Threading.CancellationToken cancellationToken)
                    {
                        _ = global::System.Threading.Tasks.Task.Run(async () =>
                        {
                            await using global::Microsoft.Extensions.DependencyInjection.AsyncServiceScope scope = scopeFactory.CreateAsyncScope();

                            try
                            {
                                // The request may finish first, so its token isn't passed on.
                                global::System.Threading.CancellationToken token = global::System.Threading.CancellationToken.None;

                                switch (notification)
                                {
            """);

        foreach (EventFacts @event in events)
        {
            source.AppendLine($"                        case {@event.Event} e:");
            source.AppendLine($"                            await global::System.Threading.Tasks.Task.WhenAll(global::System.Linq.Enumerable.Select(scope.ServiceProvider.GetServices<global::VerticalSlice.Kernel.INotificationHandler<{@event.Event}>>(), handler => handler.Handle(e, token)));");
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
