using VerticalSlice.Api.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Called from VerticalSlice.Api.csproj with a response file holding one argument per line:
//   -o:<directory to write, which holds only generated files>  -d:<preprocessor symbols>  -r:<reference>  -s:<source file>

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

var outputDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Values("-o:").Single())) + Path.DirectorySeparatorChar;
var symbols = Values("-d:").SelectMany(value => value.Split(';', StringSplitOptions.RemoveEmptyEntries));
var parseOptions = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);

var trees = Values("-s:")
    .Select(path => Path.GetFullPath(path))
    .Where(path => !path.StartsWith(outputDirectory, StringComparison.Ordinal))
    .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), parseOptions, path))
    .ToArray();

var compilation = CSharpCompilation.Create(
    "VerticalSlice.Api",
    trees,
    Values("-r:").Select(path => MetadataReference.CreateFromFile(path)),
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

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

var validationFilter = compilation.GetTypeByMetadataName(WellKnownNames.ValidationFilter1);
var validationFilterPrefix = validationFilter is null
    ? null
    : validationFilter.ConstructUnboundGenericType().ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Split('<')[0] + "<";
var analyzer = new ResponseAnalyzer(compilation, request => validationFilterPrefix is not null && FiltersOf(request).Any(filter => filter.StartsWith(validationFilterPrefix, StringComparison.Ordinal)));
var routeConstants = new RouteConstantReader(compilation);
var files = EndpointsEmitter.Emit(types, analyzer.Analyze, routeConstants.Read, FiltersOf);

// Nothing is written on failure, so the last good files stay in place.
if (analyzer.Errors.Count > 0)
{
    foreach (var error in analyzer.Errors.Distinct())
        Console.WriteLine(error);

    return 1;
}

Directory.CreateDirectory(outputDirectory);

var written = files.Select(file => outputDirectory + file.FileName).ToHashSet();

foreach (var stale in Directory.GetFiles(outputDirectory, "*.cs").Where(path => !written.Contains(path)))
    File.Delete(stale);

// Always written, even when unchanged: the new timestamp is what tells MSBuild this step is up to date.
// Emit returns the stamp file last, so it's never older than the files around it.
foreach (var (fileName, source) in files)
    File.WriteAllText(outputDirectory + fileName, source.ReplaceLineEndings("\n"));

return 0;
