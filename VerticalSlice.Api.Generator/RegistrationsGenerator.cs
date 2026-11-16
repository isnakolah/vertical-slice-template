using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace VerticalSlice.Api.Generator;

/// <summary>
/// Replaces runtime assembly scanning. Reads every type declared in the project once, then emits
/// the service registrations and the feature manifest as source, and reports diagnostics. Endpoint
/// mappings come from VerticalSlice.Api.EndpointWriter instead, because Rider's Endpoints window doesn't
/// read source generator output.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class RegistrationsGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var types = context.SyntaxProvider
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
                var distinct = all
                    .GroupBy(facts => facts.ClrFullName)
                    .Select(group => group.First())
                    .OrderBy(facts => facts.ClrFullName, StringComparer.Ordinal)
                    .ToArray();

                return new EquatableArray<TypeFacts>(distinct);
            });

        context.RegisterSourceOutput(types, static (spc, all) =>
        {
            var facts = all.ToArray();

            Diagnostics.Report(spc, facts);

            spc.AddSource("ServiceRegistrations.g.cs", ServiceRegistrationsEmitter.Emit(facts));
            spc.AddSource("FeatureManifest.g.cs", FeatureManifestEmitter.Emit(facts));
        });
    }
}
