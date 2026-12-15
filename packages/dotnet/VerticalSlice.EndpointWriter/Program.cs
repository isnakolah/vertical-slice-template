using VerticalSlice.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Called from VerticalSlice.Build/VerticalSlice.App.targets with a response file holding one argument per line:
//   -m:<path of EndpointMappings.cs>  -g:<path of GeneratedMappings.cs>  -n:<the app's root namespace>
//   -l:<file to list the written files in>  -d:<preprocessor symbols>  -r:<reference>  -s:<source file>
//
// Each feature's mappings are written into its Features.* folder, beside its Routes.cs. Files this
// writer wrote before are recognised by their header, so it never deletes or overwrites anything else.
// It also writes <DTO>.Mapping.cs beside each DTO with a generated mapping: see MappingsEmitter.

if (args.Length != 1 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: VerticalSlice.EndpointWriter <response file>");
    return 1;
}

string[] arguments = File.ReadAllLines(args[0]);

string[] Values(string prefix) => arguments
    .Where(line => line.StartsWith(prefix, StringComparison.Ordinal))
    .Select(line => line[prefix.Length..])
    .ToArray();

string mappingsPath = Path.GetFullPath(Values("-m:").Single());
string registryPath = Path.GetFullPath(Values("-g:").Single());
string listPath = Path.GetFullPath(Values("-l:").Single());
string appNamespace = Values("-n:").SingleOrDefault() is { Length: > 0 } ns ? ns : "App";
TypeNames.FileNamespace = appNamespace;
IEnumerable<string> symbols = Values("-d:").SelectMany(value => value.Split(';', StringSplitOptions.RemoveEmptyEntries));
CSharpParseOptions parseOptions = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);

(string Path, string Text)[] sources = Values("-s:")
    .Select(Path.GetFullPath)
    .Distinct(StringComparer.Ordinal)
    .Select(path => (Path: path, Text: File.ReadAllText(path)))
    .ToArray();

// Its own earlier output is left out: it's about to be replaced, and may refer to types that are gone.
HashSet<string> previouslyWritten = sources
    .Where(source => EndpointsEmitter.IsWrittenByEndpointWriter(source.Text))
    .Select(source => source.Path)
    .ToHashSet(StringComparer.Ordinal);

SyntaxTree[] trees = sources
    .Where(source => !previouslyWritten.Contains(source.Path))
    .Select(source => CSharpSyntaxTree.ParseText(source.Text, parseOptions, source.Path))
    .ToArray();

CSharpCompilation compilation = CSharpCompilation.Create(
    appNamespace,
    trees,
    Values("-r:").Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

// The Outcome<...>/Errors<...> unions are generated into VerticalSlice.Kernel, which apps reference, so they arrive
// with the references. Only a compilation without the kernel gets the same text the generator would emit.
if (compilation.GetTypeByMetadataName($"{ErrorTypes.Namespace}.{ErrorTypes.Outcome}`2") is null)
    compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(OutcomeArities.Render(), parseOptions, OutcomeArities.HintName));

// DTO mappings come first: handlers call their To<DTO>() and ProjectTo<DTO>() extensions, so the response
// analysis below needs them compiled in to tell what a handler returns.
MappingsEmitter dtoMappings = new MappingsEmitter(compilation, trees);
IReadOnlyList<WrittenFile> dtoMappingFiles = dtoMappings.Emit(registryPath);

compilation = compilation.AddSyntaxTrees(dtoMappingFiles.Select(file => CSharpSyntaxTree.ParseText(AppNamespace.Apply(file.Source, appNamespace), parseOptions, file.Path)));

TypeFacts[] types = ExtractTypes(compilation);

// The same decision the generator makes for pipeline steps, applied to the configured endpoint filters.
StepApplicability applicability = new StepApplicability(compilation);
System.Collections.Immutable.ImmutableArray<INamedTypeSymbol> endpointFilters = applicability.ReadConfigured(StepApplicability.EndpointFiltersAttribute);
Dictionary<string, IReadOnlyList<string>> filtersByRequest = new Dictionary<string, IReadOnlyList<string>>();

// A filter marked [AppliesToMethods("Post", "Patch")] only wraps endpoints with one of those methods. Only the endpoint
// writer knows a request's method, so this check is here rather than in StepApplicability.
bool AppliesToMethod(INamedTypeSymbol filter, TypeFacts request)
{
    AttributeData? methods = filter.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == WellKnownNames.AppliesToMethodsAttribute);

    return methods is null
        || methods.ConstructorArguments
            .SelectMany(argument => argument.Kind == TypedConstantKind.Array ? argument.Values : [argument])
            .Any(argument => string.Equals(argument.Value as string, request.Route?.Verb, StringComparison.OrdinalIgnoreCase));
}

bool Wraps(INamedTypeSymbol filter, INamedTypeSymbol symbol, TypeFacts request) =>
    applicability.AppliesTo(filter, symbol) && AppliesToMethod(filter, request);

IReadOnlyList<string> FiltersOf(TypeFacts request)
{
    if (filtersByRequest.TryGetValue(request.ClrFullName, out IReadOnlyList<string>? cached))
        return cached;

    INamedTypeSymbol? symbol = compilation.GetTypeByMetadataName(request.ClrFullName);

    string[] filters = symbol is null
        ? []
        : endpointFilters
            .Where(filter => Wraps(filter, symbol, request))
            .Select(filter => filter.Construct(symbol).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
            .ToArray();

    return filtersByRequest[request.ClrFullName] = filters;
}

// Whether a request's endpoint gets the given filter, so its 400 can be documented.
Func<TypeFacts, bool> Gets(string filterName)
{
    INamedTypeSymbol? filter = compilation.GetTypeByMetadataName(filterName);
    string prefix = filter?.ConstructUnboundGenericType().ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Split('<')[0] + "<";

    return request => filter is not null && FiltersOf(request).Any(closed => closed.StartsWith(prefix, StringComparison.Ordinal));
}

// What ASP.NET itself can refuse before any filter runs, from how the request is bound: a value that isn't text can be
// unreadable (an ID, a number, a date), and a body can also be in the wrong content type.
IEnumerable<string> BindingErrorsOf(INamedTypeSymbol request)
{
    (ITypeSymbol Type, string Source)[] bound = request.InstanceConstructors
        .SelectMany(constructor => constructor.Parameters.Select(parameter => (parameter.Type, Attributes: parameter.GetAttributes())))
        .Concat(request.GetMembers().OfType<IPropertySymbol>().Select(property => (property.Type, Attributes: property.GetAttributes())))
        .SelectMany(member => member.Attributes.Select(attribute => (member.Type, Source: attribute.AttributeClass?.ToDisplayString() ?? "")))
        .Where(member => member.Source is "Microsoft.AspNetCore.Mvc.FromRouteAttribute" or "Microsoft.AspNetCore.Mvc.FromQueryAttribute" or "Microsoft.AspNetCore.Mvc.FromBodyAttribute")
        .ToArray();

    bool hasBody = bound.Any(member => member.Source == "Microsoft.AspNetCore.Mvc.FromBodyAttribute");

    if (hasBody || bound.Any(member => member.Type.SpecialType != SpecialType.System_String))
        yield return "global::VerticalSlice.Kernel.RequestErrors.Malformed";

    if (hasBody)
        yield return "global::VerticalSlice.Kernel.RequestErrors.UnsupportedMediaType";
}

// The errors each of a request's filters declares with [FailsWith], for its ProducesErrors. An [Authorize] request
// can also be refused by authentication itself, before any filter runs: JwtBearerEvents.OnChallenge answers with
// RequestErrors.Unauthenticated. Listing it here puts it in the same 401 entry as any 401 the handler returns
// (CurrentUserErrors.NotFound), so the status is documented once, with every code it can carry.
IReadOnlyList<string> FilterErrorsOf(TypeFacts request)
{
    INamedTypeSymbol? symbol = compilation.GetTypeByMetadataName(request.ClrFullName);

    IEnumerable<string> authenticationErrors = request.RequiresAuthorization
        ? ["global::VerticalSlice.Kernel.RequestErrors.Unauthenticated"]
        : [];

    return symbol is null
        ? []
        : authenticationErrors.Concat(BindingErrorsOf(symbol)).Concat(endpointFilters
            .Where(filter => Wraps(filter, symbol, request))
            .SelectMany(filter => filter.GetAttributes())
            .Where(attribute => attribute.AttributeClass?.ToDisplayString() == "VerticalSlice.Kernel.FailsWithAttribute")
            .SelectMany(attribute => attribute.ConstructorArguments.SelectMany(argument => argument.Kind == TypedConstantKind.Array ? argument.Values : [argument]))
            .Select(argument => argument.Value)
            .OfType<ITypeSymbol>()
            .Select(error => error.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))
            .Distinct()
            .ToArray();
}

ResponseAnalyzer analyzer = new ResponseAnalyzer(compilation, hasRules: Gets(WellKnownNames.ValidationFilter1));
RouteConstantReader routeConstants = new RouteConstantReader(compilation);
EndpointDocsReader docs = new EndpointDocsReader(compilation);
IReadOnlyList<EmittedFile> files = EndpointsEmitter.Emit(types, docs.Read, analyzer.Analyze, analyzer.OutcomeOf, routeConstants.Read, FiltersOf, FilterErrorsOf, new TypeNames(compilation, trees));

// ELG023: a feature's file goes in its Features.<Feature> folder, beside its Routes.cs. With none of its requests in
// one there's no home for it, and guessing one would scatter generated files; the folder is also where the feature
// flag keys come from (README, "Add a feature").
string[] unfiledErrors = files
    .Where(file => file.Feature is not null && file.FeatureDirectory is null)
    .Select(file => $"error ELG023: None of the requests of feature '{file.Feature}' is in a Features.{file.Feature} folder, so there's nowhere to write {file.FileName}. Move them into Features.{file.Feature}/ (namespace VerticalSlice.Api.Features.{file.Feature}.*).")
    .ToArray();

// Nothing is written on failure, so the last good files stay in place.
if (analyzer.Errors.Count > 0 || docs.Errors.Count > 0 || dtoMappings.Errors.Count > 0 || unfiledErrors.Length > 0)
{
    foreach (string? error in analyzer.Errors.Concat(docs.Errors).Concat(dtoMappings.Errors).Concat(unfiledErrors).Distinct())
        Console.WriteLine(error);

    return 1;
}

// DTO mappings first: the endpoint files end with the stamp file, which has to be written last.
(string Source, string Path)[] targets = dtoMappingFiles
    .Select(file => (Source: file.Source, file.Path))
    .Concat(files.Select(file => (file.Source, Path: file.Feature is null ? mappingsPath : Path.Combine(file.FeatureDirectory!, file.FileName))))
    .ToArray();

HashSet<string> written = targets.Select(target => target.Path).ToHashSet(StringComparer.Ordinal);

// A feature that was removed or renamed leaves its old file behind otherwise.
foreach (string? stale in previouslyWritten.Where(path => !written.Contains(path)))
{
    File.Delete(stale);

    // Such as the shared folder the mappings used to be written to.
    string directory = Path.GetDirectoryName(stale)!;

    if (!Directory.EnumerateFileSystemEntries(directory).Any())
        Directory.Delete(directory);
}

// Always written, even when unchanged: the new timestamp is what tells MSBuild this step is up to date.
// Emit returns the stamp file last, so it's never older than the files around it.
foreach ((string? source, string? path) in targets)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, AppNamespace.Apply(source, appNamespace).ReplaceLineEndings("\n"));
}

// MSBuild reads this to compile files that didn't exist when the project was evaluated.
File.WriteAllLines(listPath, written);

return 0;

// Same selection, de-duplication and order as RegistrationsGenerator.
TypeFacts[] ExtractTypes(CSharpCompilation from) => trees
    .SelectMany(tree =>
    {
        SemanticModel model = from.GetSemanticModel(tree);

        return tree.GetRoot().DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .Where(declaration => declaration is not InterfaceDeclarationSyntax
                                  && (declaration.BaseList is not null || declaration.AttributeLists.Count > 0))
            .Select(declaration => model.GetDeclaredSymbol(declaration))
            .OfType<INamedTypeSymbol>()
            .Select(TypeFactsExtractor.Extract);
    })
    .OfType<TypeFacts>()
    .GroupBy(facts => facts.ClrFullName)
    .Select(group => group.First())
    .OrderBy(facts => facts.ClrFullName, StringComparer.Ordinal)
    .ToArray();
