using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace VerticalSlice.Api.Generator;

/// <summary>One status and body an endpoint can respond with.</summary>
/// <param name="StatusConstant">The status as source text, such as <c>StatusCodes.Status200OK</c>.</param>
/// <param name="BodyType">The body as <c>global::</c>-qualified source text, or null when there is none.</param>
/// <param name="IsProblem">Whether the body is written as <c>application/problem+json</c>.</param>
internal sealed record ProducedResponse(int Status, string StatusConstant, string? BodyType, bool IsProblem);

/// <summary>
/// Works out what each request's endpoint responds with on success, from the <c>Outcome&lt;T, ...&gt;</c> its handler
/// declares and the route attribute on the request. The errors are documented at startup by <c>ProducesErrors</c>.
/// </summary>
internal sealed class ResponseAnalyzer
{
    private readonly CSharpCompilation _compilation;
    private readonly INamedTypeSymbol? _request;
    private readonly INamedTypeSymbol? _done;
    private readonly INamedTypeSymbol? _httpResult;
    private readonly Dictionary<ITypeSymbol, INamedTypeSymbol> _handlerOutcomes = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<int, string> _statusConstants;
    private readonly Func<TypeFacts, bool> _hasRules;
    private readonly INamedTypeSymbol? _validationProblem;
    private readonly List<string> _errors = [];

    /// <param name="hasRules">Whether the request's endpoint gets the validation filter, for requests with rules.</param>
    public ResponseAnalyzer(CSharpCompilation compilation, Func<TypeFacts, bool> hasRules)
    {
        _compilation = compilation;
        _hasRules = hasRules;
        _validationProblem = compilation.GetTypeByMetadataName(WellKnownNames.HttpValidationProblemDetails);
        _httpResult = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Http.IResult");
        _done = compilation.GetTypeByMetadataName(WellKnownNames.Done);
        _request = compilation.GetTypeByMetadataName(WellKnownNames.Request);
        _statusConstants = ReadStatusConstants(compilation);

        INamedTypeSymbol? requestHandler = compilation.GetTypeByMetadataName(WellKnownNames.RequestHandler2);

        foreach (INamedTypeSymbol type in AllTypes(compilation.Assembly.GlobalNamespace).Where(type => type is { TypeKind: TypeKind.Class, IsAbstract: false }))
        {
            foreach (INamedTypeSymbol implemented in type.AllInterfaces)
            {
                // A request's handler declares its Outcome<...>: the single source of truth for what it answers with.
                if (SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, requestHandler)
                    && implemented.TypeArguments[1] is INamedTypeSymbol outcome && ErrorTypes.IsOutcome(outcome))
                    _handlerOutcomes[implemented.TypeArguments[0]] = outcome;
            }
        }
    }

    /// <summary>Problems that stop the responses being known, as MSBuild-format error lines.</summary>
    public IReadOnlyList<string> Errors => _errors;

    public ProducedResponse[] Analyze(TypeFacts request)
    {
        INamedTypeSymbol? symbol = _compilation.GetTypeByMetadataName(request.ClrFullName);

        if (symbol is null || OutcomeOf(request) is not { } outcome)
        {
            AddError(request.Location.ToLocation(), $"no handler for '{request.Name}' returns an Outcome<T, ...>, so its endpoint has nothing to call");
            return [];
        }

        List<Found> responses = [outcome.Success switch
        {
            SuccessKind.NoContent => new Found(204, null),
            SuccessKind.Created => new Found(201, outcome.Value),
            _ => new Found(200, outcome.Value),
        }];

        // ApiExplorer, and so the OpenAPI document, keeps only the last body it's given for a status.
        return responses
            .Select(found => new ProducedResponse(found.Status, StatusConstantFor(found.Status), found.Body?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), found.IsProblem))
            .OrderBy(response => response.Status)
            .Distinct()
            .ToArray();
    }

    /// <summary>
    /// The <c>Outcome&lt;T, ...&gt;</c> a request's handler declares, as fully qualified source text, and what its success
    /// is answered with: 204 for <see cref="SuccessKind.NoContent"/> (<c>T</c> is <c>Done</c>), 201 with <c>Location</c> for a
    /// <c>[CreateCommand]</c>, otherwise 200. Null, with an error reported, when there's no such handler or <c>T</c> is an
    /// HTTP result: handlers return values, and the route decides how they're sent.
    /// </summary>
    public HandlerOutcome? OutcomeOf(TypeFacts request)
    {
        INamedTypeSymbol? symbol = _compilation.GetTypeByMetadataName(request.ClrFullName);

        if (symbol is null || DeclaredResponseOf(symbol) is not null || _handlerOutcomes.GetValueOrDefault(symbol) is not { } outcome)
            return null;

        ITypeSymbol value = outcome.TypeArguments[0];

        if (IsHttpResult(value))
        {
            AddError(request.Location.ToLocation(), $"the handler of '{request.Name}' succeeds with an HTTP result ('{value.Name}'). Return the value itself, or Done for no body: the route attribute decides the status");
            return null;
        }

        bool isDone = SymbolEqualityComparer.Default.Equals(value, _done);

        if (request.Route is { Creates: true, Location: "" } && !isDone)
            AddError(request.Location.ToLocation(), $"'{request.Name}' creates a resource, so its [CreateCommand] needs a location naming the new resource's route");

        SuccessKind success = isDone ? SuccessKind.NoContent
            : request.Route is { Creates: true } ? SuccessKind.Created
            : SuccessKind.Ok;

        return new HandlerOutcome(outcome.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), success, value);
    }

    private bool IsHttpResult(ITypeSymbol type) =>
        _httpResult is not null && (SymbolEqualityComparer.Default.Equals(type, _httpResult) || type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, _httpResult)));

    private ITypeSymbol? DeclaredResponseOf(ITypeSymbol request) =>
        request.AllInterfaces.FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, _request))?.TypeArguments[0];

    private string StatusConstantFor(int status) =>
        _statusConstants.TryGetValue(status, out string? name) ? $"StatusCodes.{name}" : status.ToString();

    private static Dictionary<int, string> ReadStatusConstants(CSharpCompilation compilation)
    {
        IEnumerable<IFieldSymbol> constants = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Http.StatusCodes")?.GetMembers().OfType<IFieldSymbol>() ?? [];

        return constants
            .Where(field => field.ConstantValue is int)
            .GroupBy(field => (int)field.ConstantValue!)
            .ToDictionary(group => group.Key, group => group.Select(field => field.Name).Order(StringComparer.Ordinal).First());
    }

    private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
    {
        foreach (INamedTypeSymbol? type in ns.GetTypeMembers().SelectMany(WithNested))
            yield return type;

        foreach (INamedTypeSymbol? child in ns.GetNamespaceMembers().SelectMany(AllTypes))
            yield return child;
    }

    private static IEnumerable<INamedTypeSymbol> WithNested(INamedTypeSymbol type) =>
        type.GetTypeMembers().SelectMany(WithNested).Prepend(type);

    private void AddError(Location location, string message)
    {
        FileLinePositionSpan span = location.GetLineSpan();
        LinePosition start = span.StartLinePosition;
        string line = location == Location.None
            ? $"error ELG005: {message}"
            : $"{span.Path}({start.Line + 1},{start.Character + 1}): error ELG005: {message}";

        if (!_errors.Contains(line))
            _errors.Add(line);
    }

    private readonly record struct Found(int Status, ITypeSymbol? Body, bool IsProblem = false);
}

/// <summary>What a success is answered with.</summary>
internal enum SuccessKind
{
    /// <summary>200 with the value as the body.</summary>
    Ok,

    /// <summary>201 with the value as the body and the new resource's URL in <c>Location</c>.</summary>
    Created,

    /// <summary>204 with no body: the value is <c>Done</c>.</summary>
    NoContent,
}

/// <summary>
/// The outcome a request's handler declares, as source text, what its success is answered with, and its success type.
/// </summary>
internal sealed record HandlerOutcome(string Type, SuccessKind Success, ITypeSymbol Value);
