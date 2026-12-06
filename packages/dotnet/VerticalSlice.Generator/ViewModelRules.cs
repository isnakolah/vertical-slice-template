using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace VerticalSlice.Generator;

/// <summary>
/// What a view model is: a read-only shape mapped from an entity and sent to clients. Requests carry request DTOs in;
/// view models carry data out. The two never mix:
/// <list type="bullet">
/// <item>ELG017: a type implements <c>IViewModel&lt;TEntity&gt;</c> exactly when its name ends in <c>ViewModel</c>.</item>
/// <item>ELG018: nothing a request carries is a view model, at any depth.</item>
/// <item>ELG019: a view model's members are values or other view models, never an entity or a request DTO.</item>
/// </list>
/// </summary>
internal static class ViewModelRules
{
    internal const string Suffix = "ViewModel";
    private const string MarkerName = "VerticalSlice.Kernel.IViewModel`1";
    private const string RequestName = "VerticalSlice.Kernel.IRequest`1";
    private const string EntityName = "VerticalSlice.Kernel.IBaseEntity";

    private static readonly DiagnosticDescriptor NameAndMarker = new(
        id: "ELG017",
        title: "View model name and IViewModel<TEntity> don't match",
        messageFormat: "{0}",
        category: "VerticalSlice.ViewModels",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor ViewModelAsInput = new(
        id: "ELG018",
        title: "View model used as request input",
        messageFormat: "{0}",
        category: "VerticalSlice.ViewModels",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor DisallowedMember = new(
        id: "ELG019",
        title: "View model member is an entity or a request DTO",
        messageFormat: "{0}",
        category: "VerticalSlice.ViewModels",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static void Register(IncrementalGeneratorInitializationContext context)
    {
        // The whole compilation: what a request carries depends on the types of its members, at any depth.
        IncrementalValueProvider<EquatableArray<Finding>> findings = context.CompilationProvider.Select(static (compilation, token) =>
            new EquatableArray<Finding>(Analyze(compilation, token).ToArray()));

        context.RegisterSourceOutput(findings, static (spc, all) =>
        {
            foreach (Finding finding in all)
                spc.ReportDiagnostic(finding.ToDiagnostic());
        });
    }

    internal static IEnumerable<Finding> Analyze(Compilation compilation, CancellationToken token = default)
    {
        INamedTypeSymbol? marker = compilation.GetTypeByMetadataName(MarkerName);

        if (marker is null)
            yield break;

        INamedTypeSymbol? request = compilation.GetTypeByMetadataName(RequestName);
        INamedTypeSymbol? entity = compilation.GetTypeByMetadataName(EntityName);
        INamedTypeSymbol[] types = SourceTypes(compilation.Assembly.GlobalNamespace).ToArray();

        bool IsViewModel(ITypeSymbol type) => type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, marker));
        bool IsEntity(ITypeSymbol type) => entity is not null && (SymbolEqualityComparer.Default.Equals(type, entity) || type.AllInterfaces.Contains(entity, SymbolEqualityComparer.Default));

        // ELG017
        foreach (INamedTypeSymbol? type in types.Where(t => t.TypeKind is TypeKind.Class or TypeKind.Struct))
        {
            token.ThrowIfCancellationRequested();

            bool named = type.Name.EndsWith(Suffix, StringComparison.Ordinal);
            bool marked = IsViewModel(type);

            if (marked && !named)
                yield return Finding.At(NameAndMarker, type, $"'{type.Name}' implements IViewModel<TEntity> but its name doesn't end in '{Suffix}'. Rename it to '{type.Name}{Suffix}', or remove IViewModel if it isn't read from an entity.");
            else if (named && !marked)
                yield return Finding.At(NameAndMarker, type, $"'{type.Name}' ends in '{Suffix}' but doesn't implement IViewModel<TEntity>. Implement it with the entity it's read from, or rename the type.");
        }

        // ELG018: everything a request carries, walked from each request's members. What's reached that isn't a
        // view model is a request DTO.
        HashSet<ITypeSymbol> requestDtos = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        Queue<ITypeSymbol> pending = new Queue<ITypeSymbol>(types.Where(t => request is not null && t.TypeKind is TypeKind.Class or TypeKind.Struct
            && t.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, request))));

        while (pending.Count > 0)
        {
            ITypeSymbol carrier = pending.Dequeue();

            if (!requestDtos.Add(carrier))
                continue;

            foreach (IPropertySymbol property in Properties(carrier))
            {
                foreach (ITypeSymbol part in Parts(property.Type))
                {
                    if (IsViewModel(part))
                        yield return Finding.At(ViewModelAsInput, property, $"'{carrier.Name}.{property.Name}' is a {Display(property.Type)}. View models are output only: take a request DTO here instead.");
                    else if (IsCarried(part) && !requestDtos.Contains(part))
                        pending.Enqueue(part);
                }
            }
        }

        // ELG019
        foreach (INamedTypeSymbol? viewModel in types.Where(IsViewModel))
        {
            foreach (IPropertySymbol property in Properties(viewModel))
            {
                foreach (ITypeSymbol part in Parts(property.Type))
                {
                    if (IsEntity(part))
                        yield return Finding.At(DisallowedMember, property, $"'{viewModel.Name}.{property.Name}' is a {Display(property.Type)}, which is an entity. View model members are values or other view models: map it to a view model.");
                    else if (!IsViewModel(part) && requestDtos.Contains(part))
                        yield return Finding.At(DisallowedMember, property, $"'{viewModel.Name}.{property.Name}' is a {Display(property.Type)}, which requests take as input. View model members are values or other view models: use a view model.");
                }
            }
        }

        // A type declared in this project whose members are walked too: a class or record, not a value such as a
        // strong ID or an enum.
        static bool IsCarried(ITypeSymbol type) =>
            type is INamedTypeSymbol { TypeKind: TypeKind.Class, DeclaringSyntaxReferences.Length: > 0 } && type.SpecialType == SpecialType.None;
    }

    private static IEnumerable<INamedTypeSymbol> SourceTypes(INamespaceSymbol ns)
    {
        foreach (INamespaceOrTypeSymbol member in ns.GetMembers())
        {
            if (member is INamespaceSymbol child)
            {
                foreach (INamedTypeSymbol type in SourceTypes(child))
                    yield return type;
            }
            else if (member is INamedTypeSymbol type && type.DeclaringSyntaxReferences.Length > 0)
            {
                yield return type;

                foreach (INamedTypeSymbol? nested in type.GetTypeMembers().Where(t => t.DeclaringSyntaxReferences.Length > 0))
                    yield return nested;
            }
        }
    }

    // Instance properties a value is carried in. Delegates, such as a view model's Mapping rules, carry no data.
    private static IEnumerable<IPropertySymbol> Properties(ITypeSymbol type) =>
        type.GetMembers().OfType<IPropertySymbol>()
            .Where(p => !p.IsStatic && !p.IsIndexer && p.Name != "EqualityContract" && p.Type.TypeKind != TypeKind.Delegate);

    // The type and what it holds: array elements, T in T?, and type arguments of collections and dictionaries.
    private static IEnumerable<ITypeSymbol> Parts(ITypeSymbol type)
    {
        yield return type;

        IEnumerable<ITypeSymbol> inner = type switch
        {
            IArrayTypeSymbol array => new[] { array.ElementType },
            INamedTypeSymbol { IsGenericType: true, TypeKind: not TypeKind.Delegate } named => named.TypeArguments,
            _ => Array.Empty<ITypeSymbol>(),
        };

        foreach (ITypeSymbol? part in inner.SelectMany(Parts))
            yield return part;
    }

    private static string Display(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

    internal sealed record Finding(string Id, string Message, string FilePath, TextSpan Span, LinePositionSpan LineSpan)
    {
        private static readonly Dictionary<string, DiagnosticDescriptor> Descriptors = new()
        {
            [NameAndMarker.Id] = NameAndMarker,
            [ViewModelAsInput.Id] = ViewModelAsInput,
            [DisallowedMember.Id] = DisallowedMember,
        };

        public static Finding At(DiagnosticDescriptor descriptor, ISymbol symbol, string message)
        {
            Location location = symbol.Locations.FirstOrDefault(l => l.IsInSource) ?? Location.None;

            return new Finding(descriptor.Id, message, location.SourceTree?.FilePath ?? "", location.SourceSpan, location.GetLineSpan().Span);
        }

        public Diagnostic ToDiagnostic() =>
            Diagnostic.Create(Descriptors[Id], FilePath.Length == 0 ? Location.None : Location.Create(FilePath, Span, LineSpan), Message);
    }
}
