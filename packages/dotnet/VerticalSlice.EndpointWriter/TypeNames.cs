using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace VerticalSlice.Generator;

/// <summary>
/// Answers what <see cref="EndpointsEmitter"/> needs to replace <c>global::</c>-qualified names with short
/// ones: where a name's namespace ends, and whether the short name still means the same type in a file.
/// </summary>
internal sealed class TypeNames(CSharpCompilation compilation, IEnumerable<SyntaxTree> trees)
{
    /// <summary>
    /// The namespace generated files are declared in: the app's root namespace, from <c>-n:</c>. Set once, before
    /// anything is emitted.
    /// </summary>
    public static string FileNamespace { get; set; } = "App";

    // The file's namespace and the ones enclosing it, innermost first: A.B.C gives A.B.C, A.B, A and the global one.
    private static string[] EnclosingNamespaces =>
        [.. Enumerable.Range(0, FileNamespace.Count(c => c == '.') + 1).Select(dropped => string.Join('.', FileNamespace.Split('.').SkipLast(dropped))), ""];

    /// <summary>Namespaces every file in the project already imports, through <c>global using</c>.</summary>
    public IReadOnlySet<string> GlobalUsings { get; } = trees
        .SelectMany(tree => tree.GetRoot().DescendantNodes(node => node is CompilationUnitSyntax).OfType<UsingDirectiveSyntax>())
        .Where(directive => directive.GlobalKeyword != default && directive.Alias is null && directive.StaticKeyword == default && directive.Name is not null)
        .Select(directive => directive.Name!.ToString().Replace("global::", ""))
        .ToHashSet(StringComparer.Ordinal);

    private readonly Dictionary<string, INamespaceSymbol?> _namespaces = new(StringComparer.Ordinal);

    /// <summary>Splits <c>A.B.Type.Member</c> into its namespace, <c>A.B</c>, and the rest, <c>Type.Member</c>.</summary>
    public (string Namespace, string TypePath)? Split(string dottedPath)
    {
        string[] segments = dottedPath.Split('.');
        INamespaceSymbol current = compilation.GlobalNamespace;
        int consumed = 0;

        while (consumed < segments.Length - 1
               && current.GetNamespaceMembers().FirstOrDefault(ns => ns.Name == segments[consumed]) is { } next)
        {
            current = next;
            consumed++;
        }

        return consumed == 0 && segments.Length == 1
            ? null
            : (string.Join('.', segments[..consumed]), string.Join('.', segments[consumed..]));
    }

    /// <summary>
    /// True when <paramref name="name"/> written alone, in a file in <see cref="FileNamespace"/> that imports
    /// <paramref name="usings"/>, binds to the type of that name in <paramref name="ns"/>, following C# lookup:
    /// enclosing namespaces first, then the imported ones, where more than one match is ambiguous.
    /// </summary>
    public bool ResolvesTo(string ns, string name, int arity, IEnumerable<string> usings)
    {
        foreach (string enclosing in EnclosingNamespaces)
        {
            if (HasType(enclosing, name, arity))
                return enclosing == ns;
        }

        string[] matches = usings
            .Concat(GlobalUsings)
            .Distinct(StringComparer.Ordinal)
            .Where(imported => HasType(imported, name, arity))
            .Take(2)
            .ToArray();

        return matches is [var only] && only == ns;
    }

    private bool HasType(string ns, string name, int arity) =>
        Namespace(ns)?.GetTypeMembers(name, arity).Any(IsAccessible) == true;

    private bool IsAccessible(INamedTypeSymbol type) =>
        type.DeclaredAccessibility == Accessibility.Public
        || SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly);

    private INamespaceSymbol? Namespace(string dotted)
    {
        if (_namespaces.TryGetValue(dotted, out INamespaceSymbol? cached))
            return cached;

        INamespaceSymbol? current = compilation.GlobalNamespace;

        foreach (string segment in dotted.Split('.', StringSplitOptions.RemoveEmptyEntries))
            current = current?.GetNamespaceMembers().FirstOrDefault(ns => ns.Name == segment);

        return _namespaces[dotted] = current;
    }
}
