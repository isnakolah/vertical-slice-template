using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace VerticalSlice.Generator;

/// <summary>
/// Replaces runtime assembly scanning and MediatR. Reads every type declared in the project once, then
/// emits the service registrations, the feature manifest and one pipeline per request as source, and
/// reports diagnostics. Endpoint
/// mappings come from VerticalSlice.EndpointWriter instead, because Rider's Endpoints window doesn't
/// read source generator output.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class RegistrationsGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // The kernel declares Error and gets the Outcome<T, ...>/Errors<...> unions for every arity. An app references
        // them from the kernel, and gets everything below, in its own namespace (see AppNamespace).
        IncrementalValueProvider<bool> isKernel = context.CompilationProvider.Select(static (compilation, _) => AppNamespace.IsKernel(compilation));
        IncrementalValueProvider<string> appNamespace = AppNamespace.Provider(context);

        context.RegisterSourceOutput(isKernel, static (spc, kernel) =>
        {
            if (kernel)
                spc.AddSource(OutcomeArities.HintName, OutcomeArities.Render());
        });

        IncrementalValueProvider<EquatableArray<TypeFacts>> types = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) =>
                    node is TypeDeclarationSyntax declaration and not InterfaceDeclarationSyntax
                    && (declaration.BaseList is not null || declaration.AttributeLists.Count > 0),
                transform: static (ctx, _) =>
                    ctx.SemanticModel.GetDeclaredSymbol(ctx.Node) is INamedTypeSymbol symbol
                        ? TypeFactsExtractor.Extract(symbol)
                        : null)
            .Where(static facts => facts is not null)
            .Select(static (facts, _) => facts!)
            .Collect()
            .Select(static (all, _) =>
            {
                // Partial types appear once per declaration. Ordinal order keeps the output the
                // same on every machine, whatever order the compiler receives the files in.
                TypeFacts[] distinct = all
                    .GroupBy(facts => facts.ClrFullName)
                    .Select(group => group.First())
                    .OrderBy(facts => facts.ClrFullName, StringComparer.Ordinal)
                    .ToArray();

                return new EquatableArray<TypeFacts>(distinct);
            });

        context.RegisterSourceOutput(types.Combine(isKernel).Combine(appNamespace), static (spc, input) =>
        {
            ((EquatableArray<TypeFacts> all, bool kernel), string ns) = input;

            if (kernel)
                return;

            TypeFacts[] facts = all.ToArray();

            Diagnostics.Report(spc, facts);

            spc.AddSource("ServiceRegistrations.g.cs", AppNamespace.Apply(ServiceRegistrationsEmitter.Emit(facts), ns));
            spc.AddSource("FeatureManifest.g.cs", AppNamespace.Apply(FeatureManifestEmitter.Emit(facts), ns));
        });

        // Lookups by name return null after a rename, and generation then quietly skips that type.
        IncrementalValueProvider<EquatableArray<string>> missingWellKnownTypes = context.CompilationProvider.Select(static (compilation, _) =>
            new EquatableArray<string>(WellKnownNames.ProjectTypes
                .Distinct()
                .Where(name => compilation.GetTypeByMetadataName(name) is null)
                .ToArray()));

        context.RegisterSourceOutput(missingWellKnownTypes, static (spc, missing) => Diagnostics.ReportMissingWellKnownTypes(spc, missing));

        // Built from the whole compilation: which steps apply depends on generic constraints and on
        // which closed interfaces the project implements. The model is equatable, so emitting only
        // reruns when a pipeline, step or event handler actually changes.
        IncrementalValueProvider<PipelineModel> pipelines = context.CompilationProvider.Select(static (compilation, token) => PipelineModel.Build(compilation, token));

        context.RegisterSourceOutput(pipelines.Combine(isKernel).Combine(appNamespace), static (spc, input) =>
        {
            ((PipelineModel model, bool kernel), string ns) = input;

            if (kernel)
                return;

            Diagnostics.Report(spc, model);

            spc.AddSource("Pipelines.g.cs", AppNamespace.Apply(PipelinesEmitter.Emit(model), ns));
            spc.AddSource("Outcomes.g.cs", AppNamespace.Apply(PipelinesEmitter.EmitOutcomeAliases(model), ns));
        });

        // From the compilation too: whether a type has rules depends on the types of its members, at any depth.
        IncrementalValueProvider<EquatableArray<ValidatorFacts>> validators = context.CompilationProvider.Select(static (compilation, token) => ValidatorModel.Build(compilation, token));

        context.RegisterSourceOutput(validators.Combine(isKernel).Combine(appNamespace), static (spc, input) =>
        {
            ((EquatableArray<ValidatorFacts> model, bool kernel), string ns) = input;

            if (!kernel)
                spc.AddSource("Validators.g.cs", AppNamespace.Apply(ValidatorsEmitter.Emit(model), ns));
        });

        NamingRules.Register(context);
        ViewModelRules.Register(context);
    }
}
