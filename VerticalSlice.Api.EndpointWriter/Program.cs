using VerticalSlice.Api.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Called from VerticalSlice.Api.csproj with a response file holding one argument per line:
//   -m:<path of EndpointMappings.cs>  -g:<path of GeneratedMappings.cs>  -l:<file to list the written files in>
//   -d:<preprocessor symbols>  -r:<reference>  -s:<source file>
//
// Each feature's mappings are written into its Features.* folder, beside its Routes.cs. Files this
// writer wrote before are recognised by their header, so it never deletes or overwrites anything else.
// It also writes <DTO>.Mapping.cs beside each DTO with a generated mapping: see MappingsEmitter.

if (args.Length != 1 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: VerticalSlice.Api.EndpointWriter <response file>");
    return 1;
}

var arguments = File.ReadAllLines(args[0]);

string[] Values(string prefix) => arguments
    .Where(line => line.StartsWith(prefix, StringComparison.Ordinal))
    .Select(line => line[prefix.Length..])
    .ToArray();

var mappingsPath = Path.GetFullPath(Values("-m:").Single());
var registryPath = Path.GetFullPath(Values("-g:").Single());
var listPath = Path.GetFullPath(Values("-l:").Single());
var symbols = Values("-d:").SelectMany(value => value.Split(';', StringSplitOptions.RemoveEmptyEntries));
var parseOptions = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);

var sources = Values("-s:")
    .Select(Path.GetFullPath)
    .Distinct(StringComparer.Ordinal)
    .Select(path => (Path: path, Text: File.ReadAllText(path)))
    .ToArray();

// Its own earlier output is left out: it's about to be replaced, and may refer to types that are gone.
var previouslyWritten = sources
    .Where(source => EndpointsEmitter.IsWrittenByEndpointWriter(source.Text))
    .Select(source => source.Path)
    .ToHashSet(StringComparer.Ordinal);

var trees = sources
    .Where(source => !previouslyWritten.Contains(source.Path))
    .Select(source => CSharpSyntaxTree.ParseText(source.Text, parseOptions, source.Path))
    .ToArray();

var compilation = CSharpCompilation.Create(
    "VerticalSlice.Api",
    trees,
    Values("-r:").Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

// DTO mappings come first: handlers call their To<DTO>() and ProjectTo<DTO>() extensions, so the response
// analysis below needs them compiled in to tell what a handler returns.
var dtoMappings = new MappingsEmitter(compilation, trees);
var dtoMappingFiles = dtoMappings.Emit(registryPath);

compilation = compilation.AddSyntaxTrees(dtoMappingFiles.Select(file => CSharpSyntaxTree.ParseText(file.Source, parseOptions, file.Path)));

// Same selection, de-duplication and order as RegistrationsGenerator.
var types = trees
    .SelectMany(tree =>
    {
        var model = compilation.GetSemanticModel(tree);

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

// The same decision the generator makes for pipeline steps, applied to the configured endpoint filters.
var applicability = new StepApplicability(compilation);
var endpointFilters = applicability.ReadConfigured(StepApplicability.EndpointFiltersAttribute);
var filtersByRequest = new Dictionary<string, IReadOnlyList<string>>();

IReadOnlyList<string> FiltersOf(TypeFacts request)
{
    if (filtersByRequest.TryGetValue(request.ClrFullName, out var cached))
        return cached;

    var symbol = compilation.GetTypeByMetadataName(request.ClrFullName);

    var filters = symbol is null
        ? []
        : endpointFilters
            .Where(filter => applicability.AppliesTo(filter, symbol))
            .Select(filter => filter.Construct(symbol).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
            .ToArray();

    return filtersByRequest[request.ClrFullName] = filters;
}

// Whether a request's endpoint gets the given filter, so its 400 can be documented.
Func<TypeFacts, bool> Gets(string filterName)
{
    var filter = compilation.GetTypeByMetadataName(filterName);
    var prefix = filter?.ConstructUnboundGenericType().ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Split('<')[0] + "<";

    return request => filter is not null && FiltersOf(request).Any(closed => closed.StartsWith(prefix, StringComparison.Ordinal));
}

var analyzer = new ResponseAnalyzer(compilation, hasRules: Gets(WellKnownNames.ValidationFilter1));
var routeConstants = new RouteConstantReader(compilation);
var files = EndpointsEmitter.Emit(types, analyzer.Analyze, routeConstants.Read, FiltersOf, new TypeNames(compilation, trees));

// Nothing is written on failure, so the last good files stay in place.
if (analyzer.Errors.Count > 0 || dtoMappings.Errors.Count > 0)
{
    foreach (var error in analyzer.Errors.Concat(dtoMappings.Errors).Distinct())
        Console.WriteLine(error);

    return 1;
}

// DTO mappings first: the endpoint files end with the stamp file, which has to be written last.
var targets = dtoMappingFiles
    .Select(file => (Source: file.Source, file.Path))
    .Concat(files.Select(file => (file.Source, Path: file.Feature is null ? mappingsPath : Path.Combine(file.FeatureDirectory ?? DirectoryForUnfiledFeature(file.Feature), file.FileName))))
    .ToArray();

var written = targets.Select(target => target.Path).ToHashSet(StringComparer.Ordinal);

// A feature that was removed or renamed leaves its old file behind otherwise.
foreach (var stale in previouslyWritten.Where(path => !written.Contains(path)))
{
    File.Delete(stale);

    // Such as the shared folder the mappings used to be written to.
    var directory = Path.GetDirectoryName(stale)!;

    if (!Directory.EnumerateFileSystemEntries(directory).Any())
        Directory.Delete(directory);
}

// Always written, even when unchanged: the new timestamp is what tells MSBuild this step is up to date.
// Emit returns the stamp file last, so it's never older than the files around it.
foreach (var (source, path) in targets)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, source.ReplaceLineEndings("\n"));
}

// MSBuild reads this to compile files that didn't exist when the project was evaluated.
File.WriteAllLines(listPath, written);

return 0;

// Where a feature's file goes when none of its requests is inside a Features.* folder, so there's no
// obvious home for it. Called with the feature name taken from the requests' namespace, such as "Billing".
string DirectoryForUnfiledFeature(string feature)
{
    // TODO(human)
    throw new NotImplementedException($"No Features.* folder holds the requests of feature '{feature}'.");
}
