using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace VerticalSlice.Api.Generator;

/// <summary>
/// Replaces runtime assembly scanning and MediatR. Reads every type declared in the project once, then
/// emits the service registrations, the feature manifest and one pipeline per request as source, and
/// reports diagnostics. Endpoint
/// mappings come from VerticalSlice.Api.EndpointWriter instead, because Rider's Endpoints window doesn't
/// read source generator output.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class RegistrationsGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Outcome<T, ...>/Errors<...> for every arity. Post-initialization output is part of the compilation the
        // rest of this generator reads, so the pipeline model resolves the outcomes requests declare.
        context.RegisterPostInitializationOutput(static output =>
            output.AddSource(OutcomeArities.HintName, OutcomeArities.Render()));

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

        context.RegisterSourceOutput(types, static (spc, all) =>
        {
            TypeFacts[] facts = all.ToArray();

            Diagnostics.Report(spc, facts);

            spc.AddSource("ServiceRegistrations.g.cs", ServiceRegistrationsEmitter.Emit(facts));
            spc.AddSource("FeatureManifest.g.cs", FeatureManifestEmitter.Emit(facts));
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

        context.RegisterSourceOutput(pipelines, static (spc, model) =>
        {
            Diagnostics.Report(spc, model);

            spc.AddSource("Pipelines.g.cs", PipelinesEmitter.Emit(model));
            spc.AddSource("Outcomes.g.cs", PipelinesEmitter.EmitOutcomeAliases(model));
        });

        // From the compilation too: whether a type has rules depends on the types of its members, at any depth.
        IncrementalValueProvider<EquatableArray<ValidatorFacts>> validators = context.CompilationProvider.Select(static (compilation, token) => ValidatorModel.Build(compilation, token));

        context.RegisterSourceOutput(validators, static (spc, model) => spc.AddSource("Validators.g.cs", ValidatorsEmitter.Emit(model)));

        NamingRules.Register(context);
        ViewModelRules.Register(context);
    }
}
