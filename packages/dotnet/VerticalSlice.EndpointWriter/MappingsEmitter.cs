using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace VerticalSlice.Generator;

/// <summary>A file to write at an absolute path.</summary>
internal sealed record WrittenFile(string Path, string Source);

/// <summary>
/// Writes <c>&lt;ViewModel&gt;.Mapping.cs</c> beside each view model that implements <c>IViewModel&lt;TEntity&gt;</c>, is partial and
/// has no <c>Mapping(Profile)</c> method left. Each file holds two mappings built from the same rules:
/// <list type="bullet">
/// <item><c>Projection</c>, an expression EF translates to SQL. Nested view models are inlined into it, because EF can't
/// translate a call to a method of ours.</item>
/// <item><c>From</c>, plain code for entities already in memory. Nested view models call their own <c>From</c>.</item>
/// </list>
/// Members come from the view model's <c>Mapping</c> rules first, then by name, then by flattening. Anything else is an
/// error, so a member can't silently stay empty the way AutoMapper left unmatched ones.
/// </summary>
internal sealed class MappingsEmitter
{
    private const string MarkerName = "VerticalSlice.Kernel.IViewModel`1";
    private const string MappingName = "VerticalSlice.Kernel.Mapping`2";
    private const string MapIgnoreName = "VerticalSlice.Kernel.MapIgnoreAttribute";
    private const string RulesMember = "Mapping";
    private const string DefaultParameter = "from";

    // EndpointsEmitter's marker, so the writer recognises these files as its own and replaces or deletes them.
    private const string Marker = "// Written by VerticalSlice.EndpointWriter";

    private static readonly SymbolDisplayFormat Qualified = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private readonly Compilation _compilation;
    private readonly IReadOnlyList<SyntaxTree> _trees;
    private readonly INamedTypeSymbol? _marker;
    private readonly INamedTypeSymbol? _mapping;
    private readonly INamedTypeSymbol? _mapIgnore;
    private readonly List<string> _errors = [];
    private readonly Dictionary<INamedTypeSymbol, ViewModel> _viewModels = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<string, ViewModel> _viewModelsByMethod = new(StringComparer.Ordinal);

    public MappingsEmitter(CSharpCompilation compilation, IReadOnlyList<SyntaxTree> trees)
    {
        // Nullable annotations decide whether a member may be null, so read the code with them on.
        _compilation = compilation.WithOptions(compilation.Options.WithNullableContextOptions(NullableContextOptions.Enable));
        _trees = trees;
        _marker = _compilation.GetTypeByMetadataName(MarkerName);
        _mapping = _compilation.GetTypeByMetadataName(MappingName);
        _mapIgnore = _compilation.GetTypeByMetadataName(MapIgnoreName);
    }

    public IReadOnlyList<string> Errors => _errors;

    /// <summary>One file per mapped view model, then the registry listing them all.</summary>
    public IReadOnlyList<WrittenFile> Emit(string registryPath)
    {
        if (_marker is null || _mapping is null)
            return [];

        Collect();

        List<WrittenFile> files = _viewModels.Values
            .OrderBy(viewModel => viewModel.Type.ToDisplayString(), StringComparer.Ordinal)
            .Select(viewModel => new WrittenFile(PathBeside(viewModel), EmitViewModel(viewModel)))
            .ToList();

        files.Add(new WrittenFile(registryPath, EmitRegistry()));

        return files;
    }

    // ---- Finding view models and their rules ----------------------------------------------------------------

    private void Collect()
    {
        foreach (SyntaxTree tree in _trees)
        {
            SemanticModel model = _compilation.GetSemanticModel(tree);

            foreach (TypeDeclarationSyntax declaration in tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                if (declaration is InterfaceDeclarationSyntax || model.GetDeclaredSymbol(declaration) is not { } type)
                    continue;

                INamedTypeSymbol? marker = type.Interfaces.FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, _marker));

                if (marker is null)
                    continue;

                if (!declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
                {
                    Error(declaration.Identifier.GetLocation(), "ELG014", $"'{type.Name}' implements IViewModel but isn't partial. Declare it partial so its mapping can be written beside it.");
                    continue;
                }

                if (type.ContainingType is not null)
                {
                    Error(declaration.Identifier.GetLocation(), "ELG014", $"'{type.Name}' is nested in another type. Move it to the top level so its mapping can be written beside it.");
                    continue;
                }

                INamedTypeSymbol entity = (INamedTypeSymbol)marker.TypeArguments[0];
                Rules? rules = ReadRules(type, entity);
                HandWritten? projection = ReadHandWrittenProjection(type);
                bool hasFrom = type.GetMembers("From").OfType<IMethodSymbol>()
                    .Any(m => m.IsStatic && m.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), entity));

                if (rules is not null && projection is not null && hasFrom)
                    Error(rules.Location, "ELG010", $"'{type.Name}' writes both Projection and From by hand, so its Mapping rules aren't used. Remove Mapping, or one of the hand-written members.");

                ViewModel viewModel = new ViewModel(type, entity, declaration, model, rules, projection, hasFrom);

                _viewModels[type] = viewModel;
                _viewModelsByMethod[$"To{type.Name}"] = viewModel;
            }
        }
    }

    // A Projection the view model writes itself. Kept as a lambda when it is one, so a view model that nests
    // this one can inline it: EF can't call Projection from inside another projection.
    private HandWritten? ReadHandWrittenProjection(INamedTypeSymbol type)
    {
        ISymbol? member = type.GetMembers("Projection").FirstOrDefault(m => m.IsStatic && m is IFieldSymbol or IPropertySymbol);

        if (member?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not { } syntax)
            return null;

        ExpressionSyntax? value = syntax switch
        {
            VariableDeclaratorSyntax field => field.Initializer?.Value,
            PropertyDeclarationSyntax property => property.ExpressionBody?.Expression ?? property.Initializer?.Value,
            _ => null,
        };

        (ParameterSyntax? parameter, ExpressionSyntax? body) = value switch
        {
            SimpleLambdaExpressionSyntax { ExpressionBody: { } expression } lambda => (lambda.Parameter, expression),
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1, ExpressionBody: { } expression } lambda => (lambda.ParameterList.Parameters[0], expression),
            _ => (null, null),
        };

        SemanticModel model = _compilation.GetSemanticModel(syntax.SyntaxTree);
        Location location = member.Locations.FirstOrDefault() ?? Microsoft.CodeAnalysis.Location.None;

        return parameter is null
            ? new HandWritten(null, "", null, model, location)
            : new HandWritten(body, parameter.Identifier.Text, model.GetDeclaredSymbol(parameter), model, location);
    }

    private Rules? ReadRules(INamedTypeSymbol type, INamedTypeSymbol entity)
    {
        IPropertySymbol? property = type.GetMembers(RulesMember).OfType<IPropertySymbol>()
            .FirstOrDefault(p => SymbolEqualityComparer.Default.Equals(p.Type.OriginalDefinition, _mapping));

        if (property?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not PropertyDeclarationSyntax syntax)
            return null;

        Location location = syntax.Identifier.GetLocation();
        System.Collections.Immutable.ImmutableArray<ITypeSymbol> arguments = ((INamedTypeSymbol)property.Type).TypeArguments;

        if (!SymbolEqualityComparer.Default.Equals(arguments[0], entity) || !SymbolEqualityComparer.Default.Equals(arguments[1], type))
        {
            Error(location, "ELG010", $"'{type.Name}.Mapping' must be a Mapping<{entity.Name}, {type.Name}>: the entity its IViewModel names, then the view model itself.");
            return null;
        }

        ExpressionSyntax? body = syntax.ExpressionBody?.Expression
                   ?? syntax.AccessorList?.Accessors.SingleOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration))?.ExpressionBody?.Expression;

        (ParameterSyntax? parameter, BaseObjectCreationExpressionSyntax? initializer) = body switch
        {
            SimpleLambdaExpressionSyntax { ExpressionBody: BaseObjectCreationExpressionSyntax creation } lambda => (lambda.Parameter, creation),
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1, ExpressionBody: BaseObjectCreationExpressionSyntax creation } lambda => (lambda.ParameterList.Parameters[0], creation),
            _ => (null, null),
        };

        if (parameter is null || initializer is not { Initializer: { } init } || initializer.ArgumentList is { Arguments.Count: > 0 } || !init.IsKind(SyntaxKind.ObjectInitializerExpression))
        {
            Error(location, "ELG010", $"'{type.Name}.Mapping' must be a single lambda returning an object initializer: 'Mapping => from => new() {{ Member = from.Value, ... }}'.");
            return null;
        }

        SemanticModel model = _compilation.GetSemanticModel(syntax.SyntaxTree);
        Dictionary<string, ExpressionSyntax> assignments = new Dictionary<string, ExpressionSyntax>(StringComparer.Ordinal);

        foreach (ExpressionSyntax expression in init.Expressions)
        {
            if (expression is not AssignmentExpressionSyntax { Left: IdentifierNameSyntax member } assignment)
            {
                Error(expression.GetLocation(), "ELG010", $"each entry in '{type.Name}.Mapping' must assign one member, as in 'Name = from.Feature.Name'.");
                continue;
            }

            // EF can't translate ?. inside an expression tree.
            foreach (ConditionalAccessExpressionSyntax conditional in assignment.Right.DescendantNodesAndSelf().OfType<ConditionalAccessExpressionSyntax>())
                Error(conditional.GetLocation(), "ELG010", $"'?.' in the rule for '{type.Name}.{member.Identifier.Text}' can't be translated to SQL. Use '.Where(...).Select(x => x.ToSomeViewModel()).FirstOrDefault()' or a '== null ? null :' check.");

            assignments[member.Identifier.Text] = assignment.Right;
        }

        HashSet<string> identifiers = init.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken)).Select(t => t.Text).ToHashSet(StringComparer.Ordinal);

        return new Rules(parameter.Identifier.Text, model.GetDeclaredSymbol(parameter), model, assignments, identifiers, location);
    }

    // ---- Emitting ------------------------------------------------------------------------------------

    private string EmitViewModel(ViewModel viewModel)
    {
        string parameter = viewModel.Rules?.Parameter ?? DefaultParameter;
        string entity = Short(viewModel, viewModel.Entity);
        string self = Short(viewModel, viewModel.Type);

        string? projection = viewModel.Projection is null ? Initializer(viewModel, parameter, Mode.Projection, indent: 8, [viewModel.Type], ReservedNames()) : null;
        // A hand-written Projection is the mapping: From compiles it rather than mapping by convention, so the two agree.
        string? inMemory = viewModel.HasFrom || viewModel.Projection is not null ? null : Members(viewModel, parameter, Mode.InMemory, indent: 8, [viewModel.Type], ReservedNames());

        StringBuilder source = new StringBuilder();

        source.AppendLine($"""
            {Marker} from {Path.GetFileName(viewModel.Declaration.SyntaxTree.FilePath)}
            // before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
            // Projection or From in the view model yourself, and this file leaves that member out.
            #nullable enable

            """);

        foreach (UsingDirectiveSyntax directive in ((CompilationUnitSyntax)viewModel.Declaration.SyntaxTree.GetRoot()).Usings)
            source.AppendLine(directive.ToString());

        if (!viewModel.Type.ContainingNamespace.IsGlobalNamespace)
            source.AppendLine($"\nnamespace {viewModel.Type.ContainingNamespace.ToDisplayString()};");

        // Only the members the view model doesn't write itself.
        List<string> members = new List<string>();

        if (projection is not null)
            members.Add($$"""
                    /// <summary>Reads a <see cref="{{entity}}"/> as this view model in SQL. Nested view models are inlined.</summary>
                    public static readonly System.Linq.Expressions.Expression<Func<{{entity}}, {{self}}>> Projection =
                        {{parameter}} => {{projection}};
                """);

        if (inMemory is not null)
            members.Add($$"""
                    /// <summary>Maps a <see cref="{{entity}}"/> already in memory. Navigations it reads must be loaded.</summary>
                    public static {{self}} From({{entity}} {{parameter}}) => new()
                    {
                {{inMemory}}
                    };
                """);

        if (viewModel.Projection is not null && !viewModel.HasFrom)
            members.Add($$"""
                    private static Func<{{entity}}, {{self}}>? _compiledProjection;

                    /// <summary>Maps a <see cref="{{entity}}"/> already in memory with the hand-written Projection, compiled once.</summary>
                    public static {{self}} From({{entity}} {{parameter}}) => (_compiledProjection ??= Projection.Compile())({{parameter}});
                """);

        if (members.Count > 0)
            source.Append($"\npartial {KeywordOf(viewModel)} {viewModel.Type.Name}\n{{\n{string.Join("\n\n", members)}\n}}\n");

        source.AppendLine($$"""

            public static class {{viewModel.Type.Name}}Mappings
            {
                extension(IQueryable<{{entity}}> query)
                {
                    /// <summary>Selects each row as a <see cref="{{self}}"/>, in SQL.</summary>
                    public IQueryable<{{self}}> ProjectTo{{viewModel.Type.Name}}() => query.Select({{self}}.Projection);
                }

                extension({{entity}} {{parameter}})
                {
                    /// <summary>Maps this <see cref="{{entity}}"/> to a <see cref="{{self}}"/> in memory.</summary>
                    public {{self}} To{{viewModel.Type.Name}}() => {{self}}.From({{parameter}});
                }
            }
            """);

        return source.ToString();
    }

    private string EmitRegistry()
    {
        StringBuilder source = new StringBuilder();

        source.AppendLine($$"""
            {{Marker}} before each build. Don't edit this file: it lists
            // every view model with a generated mapping, so tests can check each one translates to SQL and matches in memory.
            #nullable enable

            namespace __AppNamespace__;

            public static class GeneratedMappings
            {
                public static global::System.Collections.Generic.IReadOnlyList<global::VerticalSlice.Kernel.GeneratedMapping> All { get; } =
                [
            """);

        foreach (ViewModel? viewModel in _viewModels.Values.OrderBy(d => d.Type.ToDisplayString(), StringComparer.Ordinal))
        {
            string entity = viewModel.Entity.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            string self = viewModel.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            source.AppendLine($"        new(typeof({entity}), typeof({self}), {self}.Projection, source => {self}.From(({entity})source)),");
        }

        source.AppendLine("""
                ];
            }
            """);

        return source.ToString();
    }

    private enum Mode { Projection, InMemory }

    /// <summary><c>new ViewModel { ... }</c> reading from <paramref name="source"/>, for inlining into a projection.</summary>
    private string Initializer(ViewModel viewModel, string source, Mode mode, int indent, List<INamedTypeSymbol> path, HashSet<string> reserved)
    {
        string pad = new string(' ', indent);

        return $"new {Short(viewModel, viewModel.Type)}\n{pad}{{\n{Members(viewModel, source, mode, indent + 4, path, reserved)}\n{pad}}}";
    }

    /// <summary>One <c>Member = value,</c> line per mapped member.</summary>
    private string Members(ViewModel viewModel, string source, Mode mode, int indent, List<INamedTypeSymbol> path, HashSet<string> reserved)
    {
        string pad = new string(' ', indent);
        List<string> lines = new List<string>();

        foreach (IPropertySymbol member in Targets(viewModel))
        {
            // Inlined into another view model's projection, which can only reach setters the type shares.
            if (path.Count > 1 && member.SetMethod!.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
            {
                Error(Location(member), "ELG015", $"'{viewModel.Type.Name}.{member.Name}' has a {member.SetMethod.DeclaredAccessibility.ToString().ToLowerInvariant()} setter, so {path[0].Name}'s projection can't set it when it inlines {viewModel.Type.Name}. Make it 'init'.");
                continue;
            }

            string? value = viewModel.Rules?.Assignments.TryGetValue(member.Name, out ExpressionSyntax? rule) == true
                ? Rule(viewModel, rule, source, mode, indent, path, reserved)
                : ByConvention(viewModel, member, source, mode, indent, path, reserved);

            if (value is not null)
                lines.Add($"{pad}{member.Name} = {value},");
        }

        return string.Join("\n", lines);
    }

    // Settable instance members, in declaration order. A getter-only member can't be set, so it isn't mapped.
    private IEnumerable<IPropertySymbol> Targets(ViewModel viewModel) =>
        viewModel.Type.GetMembers().OfType<IPropertySymbol>()
            .Where(p => !p.IsStatic && !p.IsIndexer && p.SetMethod is not null && p.Name != "EqualityContract")
            .Where(p => !p.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, _mapIgnore)));

    private string? ByConvention(ViewModel viewModel, IPropertySymbol member, string source, Mode mode, int indent, List<INamedTypeSymbol> path, HashSet<string> reserved)
    {
        (string Expression, ITypeSymbol? Type, string? Error)? found = Resolve(viewModel.Entity, member.Name, source);

        if (found is null)
        {
            Error(Location(member), "ELG009", $"'{viewModel.Type.Name}.{member.Name}' has no source: {viewModel.Entity.Name} has no '{member.Name}' member, even flattened, and Mapping doesn't assign it. Add a rule to Mapping, or mark it [MapIgnore] to leave it unset.");
            return null;
        }

        if (found.Value.Error is { } error)
        {
            Error(Location(member), "ELG011", $"'{viewModel.Type.Name}.{member.Name}': {error}");
            return null;
        }

        return Convert(viewModel, member, found.Value.Expression, found.Value.Type!, member.Type, mode, indent, path, reserved);
    }

    /// <summary>
    /// The entity member a view model member reads by name: <c>Name</c>, or flattened, <c>FeatureName</c> as <c>Feature.Name</c>.
    /// </summary>
    private static (string Expression, ITypeSymbol? Type, string? Error)? Resolve(ITypeSymbol type, string name, string receiver)
    {
        if (FindProperty(type, name) is { } direct)
            return ($"{receiver}.{name}", direct.Type, null);

        foreach (IPropertySymbol? navigation in Readable(type).Where(p => name.Length > p.Name.Length && name.StartsWith(p.Name, StringComparison.Ordinal) && char.IsUpper(name[p.Name.Length])))
        {
            if (navigation.Type.SpecialType != SpecialType.None || navigation.Type.TypeKind is not (TypeKind.Class or TypeKind.Struct))
                continue;

            if (Resolve(navigation.Type, name[navigation.Name.Length..], $"{receiver}.{navigation.Name}") is not { } inner)
                continue;

            if (navigation.Type.NullableAnnotation == NullableAnnotation.Annotated)
                return ("", null, $"flattening reads through '{navigation.Name}', which may be null. Add a rule to Mapping that handles null.");

            return inner;
        }

        return null;
    }

    private string? Convert(ViewModel viewModel, IPropertySymbol member, string expression, ITypeSymbol from, ITypeSymbol to, Mode mode, int indent, List<INamedTypeSymbol> path, HashSet<string> reserved)
    {
        string? Fail(string code, string message)
        {
            Error(Location(member), code, $"'{viewModel.Type.Name}.{member.Name}': {message}");
            return null;
        }

        bool mayBeNull = from.NullableAnnotation == NullableAnnotation.Annotated && from.IsReferenceType;
        bool allowsNull = to.NullableAnnotation == NullableAnnotation.Annotated || IsNullableValue(to);

        // Nested view model: read from its entity.
        if (TryGetViewModel(to, out ViewModel? nested) && SymbolEqualityComparer.Default.Equals(Plain(from), nested.Entity))
        {
            if (mayBeNull && !allowsNull)
                return Fail("ELG012", $"{from.Name} may be null, but {to.Name} isn't nullable. Make the member nullable.");

            string value = Nested(nested, expression, mode, indent, path, reserved);

            return mayBeNull ? $"{expression} == null ? null : {value}" : value;
        }

        // Collection of nested view models.
        if (ElementOf(to) is { } toElement && ElementOf(from) is { } fromElement
            && TryGetViewModel(toElement, out ViewModel? element) && SymbolEqualityComparer.Default.Equals(Plain(fromElement), element.Entity))
        {
            string? terminal = to is IArrayTypeSymbol ? "ToArray" : AcceptsList(to) ? "ToList" : null;

            if (terminal is null)
                return Fail("ELG011", $"a collection of {element.Type.Name} must be an array, List<T>, IEnumerable<T>, IReadOnlyList<T>, IReadOnlyCollection<T>, ICollection<T> or IList<T>.");

            string item = Unique(Camel(element.Entity.Name), reserved);
            string value = Nested(element, item, mode, indent, path, reserved);

            return $"{expression}.Select({item} => {value}).{terminal}()";
        }

        // Not (string)id: EF turns that into a SQL CAST, which sends clients the raw row number. It can't translate
        // StrongIds.Encode, so it reads the number and encodes it in C#. Null stays null.
        if (to.SpecialType == SpecialType.System_String
            && (IsStrongId(from) || IsNullableValue(from) && IsStrongId(((INamedTypeSymbol)from).TypeArguments[0])))
        {
            return IsNullableValue(from) && !allowsNull
                ? Fail("ELG012", $"{viewModel.Entity.Name}'s value may be null ({((INamedTypeSymbol)from).TypeArguments[0].Name}?), but the member isn't nullable. Make the member nullable, or add a rule to Mapping.")
                : $"StrongIds.Encode({expression})";
        }

        Conversion conversion = _compilation.ClassifyConversion(from, to);

        if (conversion is { Exists: true, IsImplicit: true })
        {
            return mayBeNull && to.IsReferenceType && !allowsNull
                ? Fail("ELG012", $"{viewModel.Entity.Name}'s value may be null, but the member isn't nullable. Make the member nullable, or add a rule to Mapping.")
                : expression;
        }

        if (from.TypeKind == TypeKind.Enum && to.SpecialType == SpecialType.System_String)
            return $"{expression}.ToString()";

        // Likewise a refined type's conversion to its value comes from the refined types generator.
        if (HasAttribute(from, "Text") && to.SpecialType == SpecialType.System_String)
            return $"(string){expression}";

        if (HasAttribute(from, "Number") && to.SpecialType == SpecialType.System_Int64)
            return $"(long){expression}";

        if (IsNullableValue(from))
        {
            ITypeSymbol underlying = ((INamedTypeSymbol)from).TypeArguments[0];

            if (!allowsNull)
                return Fail("ELG012", $"{viewModel.Entity.Name}'s value may be null ({underlying.Name}?), but the member isn't nullable. Make the member nullable, or add a rule to Mapping.");

            ITypeSymbol target = to.IsReferenceType ? to.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : ((INamedTypeSymbol)to).TypeArguments[0];
            // Not .Value: EF reads that as a column of the non-nullable type before the null check runs, which
            // throws on NULL. GetValueOrDefault() reads as COALESCE, and the check then picks null.
            string? inner = Convert(viewModel, member, $"{expression}.GetValueOrDefault()", underlying, target, mode, indent, path, reserved);

            // A reference type takes null as is; a value type needs the conditional typed as T?.
            return inner is null ? null
                : to.IsReferenceType ? $"{expression} == null ? null : {inner}"
                : $"{expression} == null ? null : ({to.ToDisplayString(Qualified)})({inner})";
        }

        return Fail("ELG011", $"no conversion from {from.ToDisplayString()} to {to.ToDisplayString()}. Add a rule to Mapping.");
    }

    // A nested view model: inlined into a projection, or its own From in memory.
    private string Nested(ViewModel nested, string source, Mode mode, int indent, List<INamedTypeSymbol> path, HashSet<string> reserved)
    {
        if (mode == Mode.InMemory)
            return $"{nested.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.From({source})";

        if (path.Contains(nested.Type, SymbolEqualityComparer.Default))
        {
            string cycle = string.Join(" → ", path.Append(nested.Type).Select(t => t.Name));
            Error(nested.Declaration.Identifier.GetLocation(), "ELG013", $"nested view models form a cycle ({cycle}). Break it with [MapIgnore] or a smaller view model.");
            return "default!";
        }

        if (nested.Projection is { } handWritten)
        {
            if (handWritten.Body is null)
            {
                Error(handWritten.Location, "ELG010", $"'{nested.Type.Name}.Projection' is written by hand but isn't a lambda ('from => new {nested.Type.Name} {{ ... }}'), so {path[0].Name}'s projection can't inline it.");
                return "default!";
            }

            SyntaxNode rewritten = new RuleRewriter(this, handWritten.Model, handWritten.ParameterSymbol, handWritten.Parameter, Simple(source), mode, indent, [.. path, nested.Type], reserved).Visit(handWritten.Body);

            return Reindent(rewritten.ToString().Trim(), indent - 4);
        }

        return Initializer(nested, Simple(source), mode, indent, [.. path, nested.Type], reserved);
    }

    // A rule from the view model's Mapping, read from source. In a projection, its parameter becomes the source
    // expression and To<ViewModel>() calls are inlined; in memory it's copied as written.
    private string Rule(ViewModel viewModel, ExpressionSyntax rule, string source, Mode mode, int indent, List<INamedTypeSymbol> path, HashSet<string> reserved)
    {
        Rules rules = viewModel.Rules!;
        SyntaxNode rewritten = new RuleRewriter(this, rules.Model, rules.ParameterSymbol, rules.Parameter, source, mode, indent, path, reserved).Visit(rule);

        return Reindent(rewritten.ToString().Trim(), indent);
    }

    // Copies a lambda body written in a view model: its parameter becomes the source expression, and in a
    // projection To<ViewModel>() calls are inlined.
    private sealed class RuleRewriter(MappingsEmitter emitter, SemanticModel model, IParameterSymbol? parameter, string parameterName, string source, Mode mode, int indent, List<INamedTypeSymbol> path, HashSet<string> reserved) : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
        {
            if (source != parameterName
                && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(node).Symbol, parameter))
                return SyntaxFactory.ParseExpression(Simple(source)).WithTriviaFrom(node);

            return base.VisitIdentifierName(node);
        }

        public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
        {
            if (mode == Mode.Projection
                && node is { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments.Count: 0 }
                && emitter._viewModelsByMethod.TryGetValue(access.Name.Identifier.Text, out ViewModel? nested))
            {
                string receiver = Visit(access.Expression)!.ToString().Trim();
                string inlined = emitter.Nested(nested, receiver, mode, indent, path, reserved);

                return SyntaxFactory.ParseExpression(inlined).WithTriviaFrom(node);
            }

            return base.VisitInvocationExpression(node);
        }
    }

    // ---- Helpers -------------------------------------------------------------------------------------

    private HashSet<string> ReservedNames() =>
        _viewModels.Values.Where(d => d.Rules is not null).SelectMany(d => d.Rules!.Identifiers.Append(d.Rules.Parameter)).Append(DefaultParameter).ToHashSet(StringComparer.Ordinal);

    private static string Unique(string name, HashSet<string> reserved)
    {
        string candidate = name;

        for (int i = 2; !reserved.Add(candidate); i++)
            candidate = $"{name}{i}";

        return candidate;
    }

    private static IPropertySymbol? FindProperty(ITypeSymbol type, string name) =>
        Readable(type).FirstOrDefault(p => p.Name == name);

    private static IEnumerable<IPropertySymbol> Readable(ITypeSymbol type)
    {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            foreach (IPropertySymbol property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (!property.IsStatic && !property.IsIndexer && property.GetMethod is not null && property.DeclaredAccessibility == Accessibility.Public)
                    yield return property;
            }
        }
    }

    private ITypeSymbol? ElementOf(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
            return array.ElementType;

        if (type.SpecialType == SpecialType.System_String)
            return null;

        INamedTypeSymbol enumerable = _compilation.GetSpecialType(SpecialType.System_Collections_Generic_IEnumerable_T);

        return (type is INamedTypeSymbol named && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, enumerable) ? named : null)?.TypeArguments[0]
               ?? type.AllInterfaces.FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, enumerable))?.TypeArguments[0];
    }

    // Whether a List<T> can be assigned to the member.
    private static bool AcceptsList(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsGenericType: true } named
        && named.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.List<T>" or "System.Collections.Generic.IEnumerable<T>"
            or "System.Collections.Generic.IReadOnlyList<T>" or "System.Collections.Generic.IReadOnlyCollection<T>"
            or "System.Collections.Generic.ICollection<T>" or "System.Collections.Generic.IList<T>";

    // An entity's own ID type, whose members the strong ID generator adds, so it's matched by its attribute's name;
    // or the kernel's Id, which implements IStronglyTypedId itself.
    private static bool IsStrongId(ITypeSymbol type) =>
        HasAttribute(type, "StrongId")
        || type.TypeKind == TypeKind.Struct && type.AllInterfaces.Any(i => i.Name == "IStronglyTypedId");

    // A struct marked with the kernel attribute of that name, written with or without its Attribute suffix.
    private static bool HasAttribute(ITypeSymbol type, string name) =>
        type.TypeKind == TypeKind.Struct
        && type.GetAttributes().Any(a => a.AttributeClass?.Name == name || a.AttributeClass?.Name == name + "Attribute");

    private static bool IsNullableValue(ITypeSymbol type) =>
        type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    // The type without its nullable annotation, or null when it isn't a named type, such as an array.
    private static INamedTypeSymbol? Plain(ITypeSymbol type) =>
        type is INamedTypeSymbol named ? (INamedTypeSymbol)named.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : null;

    private bool TryGetViewModel(ITypeSymbol type, out ViewModel viewModel)
    {
        viewModel = null!;
        return Plain(type) is { } plain && _viewModels.TryGetValue(plain, out viewModel!);
    }

    // The shortest name that binds the same way in the view model's own file, whose usings the mapping file copies.
    private static string Short(ViewModel viewModel, ITypeSymbol type) =>
        type.ToMinimalDisplayString(viewModel.Model, viewModel.Declaration.SpanStart);

    private static string KeywordOf(ViewModel viewModel) =>
        viewModel.Declaration switch
        {
            RecordDeclarationSyntax record when record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) => "record struct",
            RecordDeclarationSyntax => "record",
            _ => viewModel.Declaration.Keyword.Text,
        };

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    // An expression safe to put before '.Member'.
    private static string Simple(string expression) =>
        SyntaxFactory.ParseExpression(expression) is IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax or ParenthesizedExpressionSyntax
            ? expression
            : $"({expression})";

    private static string Reindent(string text, int indent)
    {
        string[] lines = text.Replace("\r\n", "\n").Split('\n');

        if (lines.Length == 1)
            return text;

        int common = lines.Skip(1).Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
        string pad = new string(' ', indent + 4);

        return string.Join("\n", lines.Take(1).Concat(lines.Skip(1).Select(l => l.Trim().Length == 0 ? "" : pad + l[common..])));
    }

    private string PathBeside(ViewModel viewModel)
    {
        string path = viewModel.Declaration.SyntaxTree.FilePath;

        return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, $"{System.IO.Path.GetFileNameWithoutExtension(path)}.Mapping.cs");
    }

    private static Location Location(ISymbol symbol) => symbol.Locations.FirstOrDefault() ?? Microsoft.CodeAnalysis.Location.None;

    private void Error(Location location, string code, string message)
    {
        FileLinePositionSpan span = location.GetLineSpan();
        LinePosition start = span.StartLinePosition;
        string line = location == Microsoft.CodeAnalysis.Location.None
            ? $"error {code}: {message}"
            : $"{span.Path}({start.Line + 1},{start.Character + 1}): error {code}: {message}";

        if (!_errors.Contains(line))
            _errors.Add(line);
    }

    private sealed record ViewModel(INamedTypeSymbol Type, INamedTypeSymbol Entity, TypeDeclarationSyntax Declaration, SemanticModel Model, Rules? Rules, HandWritten? Projection, bool HasFrom);

    /// <summary>A Projection written in the view model. Body is null when it isn't a lambda, so it can't be inlined.</summary>
    private sealed record HandWritten(ExpressionSyntax? Body, string Parameter, IParameterSymbol? ParameterSymbol, SemanticModel Model, Location Location);

    private sealed record Rules(string Parameter, IParameterSymbol? ParameterSymbol, SemanticModel Model, IReadOnlyDictionary<string, ExpressionSyntax> Assignments, ISet<string> Identifiers, Location Location);
}
