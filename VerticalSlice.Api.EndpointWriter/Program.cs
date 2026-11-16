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

var analyzer = new ResponseAnalyzer(compilation, types);
var routeConstants = new RouteConstantReader(compilation);
var files = EndpointsEmitter.Emit(types, analyzer.Analyze, routeConstants.Read);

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
