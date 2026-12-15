using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace VerticalSlice.Generator;

/// <summary>An endpoint's published text, each part as the C# expression to write into the endpoint file.</summary>
internal sealed record EndpointDocs(string Summary, string Description, IReadOnlyList<ParameterDocs> Parameters);

/// <param name="Name">The name the parameter is sent with, such as <c>status</c>.</param>
/// <param name="Description">A C# expression.</param>
internal sealed record ParameterDocs(string Name, string Description);

/// <summary>
/// Reads what an endpoint's OpenAPI operation says from the request's doc comment: <c>&lt;summary&gt;</c>,
/// <c>&lt;remarks&gt;</c> (the description) and <c>&lt;param&gt;</c>. A request with no doc comment can have the first two
/// in its route attribute instead. The compiler doesn't check doc comments here, so anything that would publish missing or
/// wrong text is ELG025.
/// </summary>
internal sealed class EndpointDocsReader(CSharpCompilation compilation)
{
    private static readonly EndpointDocs None = new EndpointDocs("\"\"", "\"\"", []);

    private readonly List<string> _errors = [];

    /// <summary>Text that can't be published, as MSBuild-format error lines.</summary>
    public IReadOnlyList<string> Errors => _errors;

    public EndpointDocs Read(TypeFacts request)
    {
        if (compilation.GetTypeByMetadataName(request.ClrFullName) is not { } symbol || request.Route is not { } route)
            return None;

        string xml = symbol.GetDocumentationCommentXml() ?? "";
        bool hasAttributeText = route.Summary.Length > 0 || route.Description.Length > 0;

        if (xml.Length == 0)
        {
            if (string.IsNullOrWhiteSpace(route.Summary) || string.IsNullOrWhiteSpace(route.Description))
                AddError(request, "needs a doc comment with a <summary> and <remarks>, which its OpenAPI operation shows. Put it above the attributes: below them it isn't read");

            return new EndpointDocs(Literal(route.Summary), Literal(route.Description), []);
        }

        // What Roslyn gives for a comment it can't parse, with nothing of the text in it.
        if (xml.StartsWith("<!--", StringComparison.Ordinal))
        {
            AddError(request, "has a doc comment that isn't valid XML. Close every tag, and write < as &lt; and & as &amp;");
            return None;
        }

        if (hasAttributeText)
        {
            AddError(request, "has text in both its doc comment and its route attribute. Keep the doc comment, and leave summary and description out of the attribute");
            return None;
        }

        XElement comment = XElement.Parse(xml, LoadOptions.PreserveWhitespace);
        DocCommentText text = new DocCommentText(compilation, symbol, message => AddError(request, message));

        foreach (XElement tag in comment.Elements().Where(tag => tag.Name.LocalName is not ("summary" or "remarks" or "param" or "seealso")))
            AddError(request, $"has a <{tag.Name.LocalName}> in its doc comment, which isn't published. Use <summary>, <remarks> and <param>, or // for a note to developers");

        return new EndpointDocs(
            Summary: Required(request, comment, "summary", text, markdown: false),
            Description: Required(request, comment, "remarks", text, markdown: true),
            Parameters: comment.Elements("param").Select(parameter => ReadParameter(request, symbol, parameter, text)).OfType<ParameterDocs>().ToArray());
    }

    private string Required(TypeFacts request, XElement comment, string tag, DocCommentText text, bool markdown)
    {
        if (comment.Element(tag) is { } element && text.Render(element, markdown) is { } rendered)
            return rendered;

        AddError(request, $"has no <{tag}> text in its doc comment, which its OpenAPI operation shows");

        return "\"\"";
    }

    private ParameterDocs? ReadParameter(TypeFacts request, INamedTypeSymbol symbol, XElement parameter, DocCommentText text)
    {
        string name = parameter.Attribute("name")?.Value ?? "";

        if (symbol.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is not { } property)
        {
            AddError(request, $"has a <param name=\"{name}\"> in its doc comment, but no parameter of that name");
            return null;
        }

        string[] attributes = DocCommentText.AttributesOf(property).Select(attribute => attribute.AttributeClass?.Name ?? "").ToArray();

        if (attributes.Contains("FromBodyAttribute"))
        {
            AddError(request, $"has a <param name=\"{name}\"> in its doc comment, but that's the body. Describe it in <remarks>");
            return null;
        }

        if (attributes.Contains("DescriptionAttribute"))
        {
            AddError(request, $"describes '{name}' in both a <param> and a [Description]. Keep the <param>");
            return null;
        }

        if (text.Render(parameter, markdown: true) is { } rendered)
            return new ParameterDocs(DocCommentText.WireNameOf(property), rendered);

        AddError(request, $"has an empty <param name=\"{name}\"> in its doc comment");

        return null;
    }

    private void AddError(TypeFacts request, string message)
    {
        FileLinePositionSpan span = request.Location.ToLocation().GetLineSpan();

        _errors.Add($"{span.Path}({span.StartLinePosition.Line + 1},{span.StartLinePosition.Character + 1}): error ELG025: '{request.Name}' {message}");
    }

    private static string Literal(string value) => SymbolDisplay.FormatLiteral(value, quote: true);
}

/// <summary>
/// Turns doc comment XML into the text clients read. A <c>&lt;see cref="..."/&gt;</c> is a link in the editor, and here it
/// becomes what clients call the thing it names:
/// <list type="bullet">
/// <item>A property: the name it's sent with, such as <c>nextCursor</c>.</item>
/// <item>An enum: its values, such as <c>Pending, Active or Suspended</c>. An enum member: its name.</item>
/// <item>A constant: its value.</item>
/// <item>A request: its method and route, such as <c>GET /api/v1/todos</c>.</item>
/// <item>An error: its code, such as <c>todo.not_found</c>.</item>
/// </list>
/// Text inside the tag is used instead when there is any. Anything else has no name clients know, so it needs that text.
/// </summary>
internal sealed class DocCommentText(CSharpCompilation compilation, INamedTypeSymbol request, Action<string> addError)
{
    // Stand-ins while the text is put together, from the range Unicode leaves for private use.
    private const char ParagraphBreak = '';
    private const char ExpressionStart = '';
    private const char ExpressionEnd = '';

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex Expression = new($"{ExpressionStart}([0-9]+){ExpressionEnd}", RegexOptions.Compiled);

    private readonly INamedTypeSymbol? _error = compilation.GetTypeByMetadataName(ErrorTypes.Error);
    private readonly List<string> _expressions = [];

    /// <summary>The element's text as a C# expression, or null when it has none.</summary>
    /// <param name="markdown">Whether clients show the text as Markdown, as they do descriptions but not summaries.</param>
    public string? Render(XElement element, bool markdown)
    {
        IEnumerable<string> paragraphs = TextOf(element, markdown)
            .Split(ParagraphBreak)
            .Select(paragraph => Whitespace.Replace(paragraph, " ").Trim())
            .Where(paragraph => paragraph.Length > 0);

        // Split puts what the group captured, an expression's index, at every odd position.
        string[] parts = Expression.Split(string.Join("\n\n", paragraphs))
            .Select((part, index) => index % 2 == 1
                ? _expressions[int.Parse(part, CultureInfo.InvariantCulture)]
                : part.Length == 0 ? "" : SymbolDisplay.FormatLiteral(part, quote: true))
            .Where(part => part.Length > 0)
            .ToArray();

        return parts.Length == 0 ? null : string.Join(" + ", parts);
    }

    /// <summary>The name a property has in a request or response: the one its binding or JSON attribute gives, or its own in camelCase.</summary>
    public static string WireNameOf(IPropertySymbol property)
    {
        foreach (AttributeData attribute in AttributesOf(property))
        {
            string name = attribute.AttributeClass?.Name ?? "";

            if (name == "JsonPropertyNameAttribute" && attribute.ConstructorArguments is [{ Value: string json }])
                return json;

            if (name.StartsWith("From", StringComparison.Ordinal) && attribute.NamedArguments.FirstOrDefault(argument => argument.Key == "Name").Value.Value is string bound)
                return bound;
        }

        return JsonNamingPolicy.CamelCase.ConvertName(property.Name);
    }

    /// <summary>A property's attributes, with those of the record parameter it comes from.</summary>
    public static IEnumerable<AttributeData> AttributesOf(IPropertySymbol property) =>
        property.ContainingType.InstanceConstructors
            .SelectMany(constructor => constructor.Parameters)
            .Where(parameter => parameter.Name == property.Name)
            .SelectMany(parameter => parameter.GetAttributes())
            .Concat(property.GetAttributes());

    private string TextOf(XElement element, bool markdown) =>
        string.Concat(element.Nodes().Select(node => node switch
        {
            XText text => text.Value,
            XElement tag => TextOfTag(tag, markdown),
            _ => "",
        }));

    private string TextOfTag(XElement tag, bool markdown)
    {
        string inner = TextOf(tag, markdown);

        switch (tag.Name.LocalName)
        {
            case "para":
                return ParagraphBreak + inner + ParagraphBreak;

            case "c":
                return markdown ? $"`{inner.Trim()}`" : inner;

            case "paramref" when tag.Attribute("name")?.Value is { } name:
                if (request.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is { } parameter)
                    return WireNameOf(parameter);

                addError($"has a <paramref name=\"{name}\"/> in its doc comment, but no parameter of that name");
                return name;

            case "see" when tag.Attribute("langword")?.Value is { } keyword:
                return keyword;

            case "see" when tag.Attribute("href")?.Value is { } url:
                return inner.Length == 0 ? url : markdown ? $"[{inner.Trim()}]({url})" : inner;

            case "see" when tag.Attribute("cref")?.Value is { } id:
                return TextOfReference(id, inner);

            default:
                addError($"uses <{tag.Name.LocalName}> in its doc comment, which can't be published. Use <c>, <para>, <paramref> or <see>");
                return inner;
        }
    }

    /// <param name="id">What Roslyn makes of the cref: <c>P:App.Page`1.NextCursor</c>, or <c>!:Name</c> when it names nothing.</param>
    private string TextOfReference(string id, string inner)
    {
        // Looked up even when there's text to use, so a link that goes nowhere fails the build.
        if (DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) is not { } symbol)
        {
            addError($"links to '{id[(id.IndexOf(':') + 1)..]}' in its doc comment, which doesn't exist or isn't imported");
            return inner;
        }

        if (!string.IsNullOrWhiteSpace(inner))
            return inner;

        switch (symbol)
        {
            case IPropertySymbol property:
                return WireNameOf(property);

            case IFieldSymbol { ContainingType.TypeKind: TypeKind.Enum } member:
                return member.Name;

            case IFieldSymbol { HasConstantValue: true, ConstantValue: { } value }:
                return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

            case INamedTypeSymbol { TypeKind: TypeKind.Enum } type:
                return ListOf(type.GetMembers().OfType<IFieldSymbol>().Where(member => member.HasConstantValue).Select(member => member.Name).ToArray());

            case INamedTypeSymbol type when TypeFactsExtractor.FindRouteAttribute(type) is not null && TypeFactsExtractor.Extract(type)?.Route is { } route:
                return $"{route.Verb.ToUpperInvariant()} /{route.Template.TrimStart('/')}";

            // The code is only known by running the error's constructor, so the endpoint file asks for it at startup.
            case INamedTypeSymbol { IsAbstract: false } type when _error is not null && ErrorTypes.InheritsFrom(type, _error):
                _expressions.Add($"global::VerticalSlice.Kernel.OutcomeHttpExtensions.CodeOf(typeof({type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}))");
                return $"{ExpressionStart}{_expressions.Count - 1}{ExpressionEnd}";

            default:
                addError($"links to '{symbol.Name}' in its doc comment, which clients have no name for. Say what it is to them: <see cref=\"{symbol.Name}\">text</see>");
                return "";
        }
    }

    private static string ListOf(string[] values) =>
        values.Length < 2 ? string.Concat(values) : $"{string.Join(", ", values[..^1])} or {values[^1]}";
}
