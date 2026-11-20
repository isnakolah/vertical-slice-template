using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace VerticalSlice.Api.Generator;

/// <summary>One status and body an endpoint can respond with.</summary>
/// <param name="StatusConstant">The status as source text, such as <c>StatusCodes.Status200OK</c>.</param>
/// <param name="BodyType">The body as <c>global::</c>-qualified source text, or null when there is none.</param>
/// <param name="IsProblem">Whether the body is written as <c>application/problem+json</c>.</param>
internal sealed record ProducedResponse(int Status, string StatusConstant, string? BodyType, bool IsProblem);

/// <summary>
/// Works out what each request's handler responds with by reading its code. An <c>IResult</c> return
/// type hides this from ASP.NET, and so does <c>ApiResponse&lt;T&gt;</c>, which sets its own status.
/// </summary>
internal sealed class ResponseAnalyzer
{
    private const string HttpResultsPrefix = "global::Microsoft.AspNetCore.Http.HttpResults.";

    private static readonly Dictionary<string, int> FrameworkResultStatuses = new()
    {
        ["Ok"] = 200,
        ["Created"] = 201,
        ["CreatedAtRoute"] = 201,
        ["Accepted"] = 202,
        ["AcceptedAtRoute"] = 202,
        ["NoContent"] = 204,
        ["BadRequest"] = 400,
        ["Unauthorized"] = 401,
        ["Forbid"] = 403,
        ["NotFound"] = 404,
        ["Conflict"] = 409,
        ["UnprocessableEntity"] = 422,
    };

    private readonly CSharpCompilation _compilation;
    private readonly INamedTypeSymbol? _customResult;
    private readonly INamedTypeSymbol? _request;
    private readonly Dictionary<ITypeSymbol, IMethodSymbol> _requestHandlers = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, IMethodSymbol> _exceptionHandlers = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<int, string> _statusConstants;
    private readonly Func<TypeFacts, bool> _hasRules;
    private readonly Func<TypeFacts, bool> _hasFluentValidators;
    private readonly INamedTypeSymbol? _validationProblem;
    private readonly INamedTypeSymbol? _pipeline;
    private readonly HashSet<ISymbol> _following = new(SymbolEqualityComparer.Default);
    private readonly List<string> _errors = [];

    /// <param name="hasRules">Whether the request's endpoint gets the validation filter, for requests with rules.</param>
    /// <param name="hasFluentValidators">Whether it gets the filter for FluentValidation validators.</param>
    public ResponseAnalyzer(CSharpCompilation compilation, Func<TypeFacts, bool> hasRules, Func<TypeFacts, bool> hasFluentValidators)
    {
        _compilation = compilation;
        _hasRules = hasRules;
        _hasFluentValidators = hasFluentValidators;
        _validationProblem = compilation.GetTypeByMetadataName(WellKnownNames.HttpValidationProblemDetails);
        _pipeline = compilation.GetTypeByMetadataName(WellKnownNames.RequestPipeline2);

        _customResult = compilation.GetTypeByMetadataName(WellKnownNames.CustomResult1);
        _request = compilation.GetTypeByMetadataName(WellKnownNames.Request);
        _statusConstants = ReadStatusConstants(compilation);

        var requestHandler = compilation.GetTypeByMetadataName(WellKnownNames.RequestHandler2);
        var exceptionHandler = compilation.GetTypeByMetadataName(WellKnownNames.ExceptionHandler);

        // Ordinal, as the generated registrations are. When two handlers cover one exception the
        // last registered wins in DI, so the last one here is the one that really responds.
        var concreteTypes = AllTypes(compilation.Assembly.GlobalNamespace)
            .Where(type => type is { TypeKind: TypeKind.Class, IsAbstract: false })
            .OrderBy(type => type.ToDisplayString(), StringComparer.Ordinal);

        foreach (var type in concreteTypes)
        {
            foreach (var implemented in type.AllInterfaces)
            {
                if (SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, requestHandler))
                    AddHandler(_requestHandlers, type, implemented, "Handle", implemented);
                else if (SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, exceptionHandler))
                    AddHandler(_exceptionHandlers, type, implemented, "HandleAsync", implemented.TypeArguments[0]);
            }
        }
    }

    /// <summary>Problems that stop the responses being known, as MSBuild-format error lines.</summary>
    public IReadOnlyList<string> Errors => _errors;

    public ProducedResponse[] Analyze(TypeFacts request)
    {
        var declared = request.Implementing(WellKnownNames.Request).FirstOrDefault()?.FirstArgument;

        if (declared is null)
            return [];

        var responses = new List<Found>();

        // These types report their own success metadata to ASP.NET, so stating it again would only duplicate it.
        if (!declared.StartsWith(HttpResultsPrefix, StringComparison.Ordinal))
        {
            var symbol = _compilation.GetTypeByMetadataName(request.ClrFullName);

            if (symbol is null || HandlerOf(symbol) is not { } handler)
            {
                AddError(request.Location.ToLocation(), $"no handler for '{request.Name}' returns the response it declares, so its pipeline has nothing to call");
                return [];
            }

            responses.AddRange(OfMethod(handler));
        }

        var ownCount = responses.Count;

        responses.AddRange(SharedResponses(request, responses));

        if (responses.Any(found => found.Body is not null && !IsClosed(found.Body)))
        {
            AddError(request.Location.ToLocation(), $"the response type of '{request.Name}' couldn't be resolved, so it can't be documented");
            return [];
        }

        // ApiExplorer, and so the OpenAPI document, keeps only the last body it's given for a status.
        // Shared responses go after the handler's own, so a validator's body is the one clients see.
        return responses
            .Select((found, index) => (Response: new ProducedResponse(found.Status, StatusConstantFor(found.Status), found.Body?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), found.IsProblem), IsShared: index >= ownCount))
            .OrderBy(item => item.Response.Status)
            .ThenBy(item => item.IsShared)
            .ThenBy(item => item.Response.BodyType, StringComparer.Ordinal)
            .Select(item => item.Response)
            .Distinct()
            .ToArray();
    }

    // Responses from the endpoint filters around the handler, read from the same exception handlers
    // that write them. A request's own 401 already covers [Authorize], which has no body to add.
    private IEnumerable<Found> SharedResponses(TypeFacts request, List<Found> ownResponses)
    {
        if (_hasRules(request))
            yield return new Found(400, _validationProblem, IsProblem: true);

        if (_hasFluentValidators(request))
            foreach (var found in OfExceptionHandler(WellKnownNames.FluentValidationException))
                yield return found;

        if (request.RequiresAuthorization && ownResponses.All(found => found.Status != 401))
            yield return new Found(401, null);

        foreach (var found in OfExceptionHandler("System.Exception"))
            yield return found;
    }

    private IEnumerable<Found> OfExceptionHandler(string exceptionName)
    {
        var exception = _compilation.GetTypeByMetadataName(exceptionName);

        if (exception is not null && _exceptionHandlers.TryGetValue(exception, out var handler))
            return OfMethod(handler);

        AddError(Location.None, $"no exception handler found for '{exceptionName}', so its response can't be documented");
        return [];
    }

    private IEnumerable<Found> OfMethod(IMethodSymbol method)
    {
        var definition = method.OriginalDefinition;

        if (!_following.Add(definition))
            return [];

        try
        {
            return definition.DeclaringSyntaxReferences
                .Select(reference => reference.GetSyntax())
                .OfType<MethodDeclarationSyntax>()
                .SelectMany(OfDeclaration)
                .ToArray();
        }
        finally
        {
            _following.Remove(definition);
        }
    }

    private IEnumerable<Found> OfDeclaration(MethodDeclarationSyntax declaration)
    {
        var model = _compilation.GetSemanticModel(declaration.SyntaxTree);

        if (declaration.ExpressionBody is { } arrow)
            foreach (var found in Classify(arrow.Expression, model))
                yield return found;

        // A lambda's returns and throws belong to the lambda, and may never reach the response.
        var nodes = declaration.DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax));

        foreach (var node in nodes)
        {
            var results = node switch
            {
                ReturnStatementSyntax { Expression: { } returned } => Classify(returned, model),
                ThrowStatementSyntax { Expression: { } thrown } => OfThrow(thrown, model),
                ThrowExpressionSyntax throwExpression => OfThrow(throwExpression.Expression, model),
                _ => [],
            };

            foreach (var found in results)
                yield return found;
        }
    }

    // Only the exact type counts, because ExceptionHandlingFilter looks handlers up by exact type.
    // A throw caught in the same method doesn't reach that filter, so it isn't a response.
    private IEnumerable<Found> OfThrow(ExpressionSyntax thrown, SemanticModel model)
    {
        var isCaughtLocally = thrown.Ancestors()
            .OfType<TryStatementSyntax>()
            .Any(attempt => attempt.Catches.Count > 0 && attempt.Block.Span.Contains(thrown.Span));

        return !isCaughtLocally
               && model.GetTypeInfo(thrown).Type is { } type
               && _exceptionHandlers.TryGetValue(type, out var handler)
            ? OfMethod(handler)
            : [];
    }

    private IEnumerable<Found> Classify(ExpressionSyntax expression, SemanticModel model)
    {
        switch (expression)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return Classify(parenthesized.Expression, model);
            case AwaitExpressionSyntax awaited:
                return Classify(awaited.Expression, model);
            case CastExpressionSyntax cast:
                return Classify(cast.Expression, model);
            case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                return Classify(postfix.Operand, model);
            case ConditionalExpressionSyntax conditional:
                return Classify(conditional.WhenTrue, model).Concat(Classify(conditional.WhenFalse, model));
            case BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression):
                return Classify(coalesce.Left, model).Concat(Classify(coalesce.Right, model));
            case SwitchExpressionSyntax switched:
                return switched.Arms.SelectMany(arm => Classify(arm.Expression, model));
            case ThrowExpressionSyntax thrown:
                return OfThrow(thrown.Expression, model);
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NullLiteralExpression):
                return [];
            case BaseObjectCreationExpressionSyntax creation:
                return OfCreation(creation, model);
            case InvocationExpressionSyntax invocation:
                return OfInvocation(invocation, model);
            case IdentifierNameSyntax identifier when InitializerOf(identifier, model) is { } initializer:
                return Classify(initializer, model);
            default:
                return OfStaticType(expression, model);
        }
    }

    private IEnumerable<Found> OfInvocation(InvocationExpressionSyntax invocation, SemanticModel model)
    {
        if (MethodOf(invocation, model) is not { } method)
            return OfStaticType(invocation, model);

        if (method.Name == "Send" && invocation.ArgumentList.Arguments.Count > 0
            && SymbolEqualityComparer.Default.Equals(method.ContainingType.OriginalDefinition, _pipeline))
            return OfSend(invocation, model);

        switch (method.ContainingType.ToDisplayString())
        {
            case "Microsoft.AspNetCore.Http.Results" or "Microsoft.AspNetCore.Http.TypedResults":
                return OfFrameworkResult(invocation, method, model);

            case "System.Threading.Tasks.Task" or "System.Threading.Tasks.ValueTask"
                when method.Name == "FromResult" && invocation.ArgumentList.Arguments.Count == 1:
                return Classify(invocation.ArgumentList.Arguments[0].Expression, model);
        }

        // Abstract methods have a declaration but no code to read, so only their type says anything.
        if (method.IsAbstract || method.OriginalDefinition.DeclaringSyntaxReferences.Length == 0)
            return OfStaticType(invocation, model);

        var responses = OfMethod(method);

        if (!method.IsGenericMethod)
            return responses;

        // The body of ApiResult.NotFound<T> says ApiResponse<T>; the call says which T. A call that
        // didn't bind says nothing, but it's being returned, so the enclosing method's type does.
        var closed = Unwrapped(method.ReturnType);

        if (!IsClosed(closed) && model.GetEnclosingSymbol(invocation.SpanStart) is IMethodSymbol enclosing)
            closed = Unwrapped(enclosing.ReturnType);

        return IsCustomResult(closed)
            ? responses.Select(found => found.Body is not null && !IsClosed(found.Body) ? found with { Body = closed } : found)
            : responses;
    }

    // This compilation has no source generator output, so a call passing a generated strongly typed
    // ID can fail to bind. Roslyn still offers the overloads: one that fits the arguments will do.
    private static IMethodSymbol? MethodOf(InvocationExpressionSyntax invocation, SemanticModel model)
    {
        var info = model.GetSymbolInfo(invocation);

        if (info.Symbol is IMethodSymbol bound)
            return bound;

        var count = invocation.ArgumentList.Arguments.Count;

        var fitting = info.CandidateSymbols
            .OfType<IMethodSymbol>()
            .Where(method => method.Parameters.Length >= count && method.Parameters.Count(parameter => !parameter.IsOptional) <= count)
            .ToArray();

        return fitting.Length == 1 ? fitting[0] : null;
    }

    private IEnumerable<Found> OfFrameworkResult(InvocationExpressionSyntax invocation, IMethodSymbol method, SemanticModel model)
    {
        if (method.Name == "Problem")
            return OfProblem(invocation, model);

        if (!FrameworkResultStatuses.TryGetValue(method.Name, out var status))
        {
            AddError(invocation.GetLocation(), $"'{method.ContainingType.Name}.{method.Name}' isn't a result the endpoint writer can document");
            return [];
        }

        return [new Found(status, method.IsGenericMethod ? method.TypeArguments[0] : null)];
    }

    // Results.Problem takes its status from a ProblemDetails or a statusCode argument, or defaults to 500.
    private IEnumerable<Found> OfProblem(InvocationExpressionSyntax invocation, SemanticModel model)
    {
        var body = _compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.ProblemDetails");
        var arguments = model.GetOperation(invocation) is IInvocationOperation operation ? operation.Arguments : [];

        var status = arguments.FirstOrDefault(argument => argument.Parameter?.Name == "statusCode")?.Value
                     ?? arguments.Select(argument => argument.Value)
                         .OfType<IObjectCreationOperation>()
                         .SelectMany(creation => creation.Initializer?.Initializers ?? [])
                         .OfType<ISimpleAssignmentOperation>()
                         .FirstOrDefault(assignment => assignment.Target is IPropertyReferenceOperation { Property.Name: "Status" })?.Value;

        // Both are int?, so a constant arrives wrapped in a conversion.
        var unwrapped = status is IConversionOperation conversion ? conversion.Operand : status;

        return [new Found(unwrapped?.ConstantValue is { HasValue: true, Value: int code } ? code : 500, body, IsProblem: true)];
    }

    private IEnumerable<Found> OfSend(InvocationExpressionSyntax invocation, SemanticModel model)
    {
        var sent = model.GetTypeInfo(invocation.ArgumentList.Arguments[0].Expression).Type;

        return sent is not null && HandlerOf(sent) is { } handler
            ? OfMethod(handler)
            : OfStaticType(invocation, model);
    }

    // A pipeline calls the IRequestHandler<TRequest, TResponse> closed over the response the request
    // declares, so a handler for the same request with another response type never runs.
    private IMethodSymbol? HandlerOf(ITypeSymbol request)
    {
        var declared = request.AllInterfaces.FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, _request));
        var handler = _compilation.GetTypeByMetadataName(WellKnownNames.RequestHandler2);

        if (declared is null || handler is null)
            return null;

        return _requestHandlers.GetValueOrDefault(handler.Construct(request, declared.TypeArguments[0]));
    }

    private IEnumerable<Found> OfCreation(BaseObjectCreationExpressionSyntax creation, SemanticModel model)
    {
        if (model.GetOperation(creation) is not IObjectCreationOperation { Type: { } type } operation || !IsCustomResult(type))
            return OfStaticType(creation, model);

        var statusCode = operation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == "statusCode");

        if (statusCode is null)
            return [new Found(200, type)];

        // ApiResponse writes a failure as ProblemDetails, with field errors when it's given some.
        if (statusCode.Value.ConstantValue is { HasValue: true, Value: int failure and >= 400 })
        {
            var hasFieldErrors = operation.Initializer?.Initializers
                .OfType<ISimpleAssignmentOperation>()
                .Any(assignment => assignment.Target is IPropertyReferenceOperation { Property.Name: "FieldErrors" }) == true;

            return [new Found(failure, hasFieldErrors ? _validationProblem : null, IsProblem: true)];
        }

        if (statusCode.Value.ConstantValue is { HasValue: true, Value: int status })
            return [new Found(status, type)];

        AddError(creation.GetLocation(), $"the status code of this '{type.Name}' isn't a constant, so it can't be documented");
        return [];
    }

    private IEnumerable<Found> OfStaticType(ExpressionSyntax expression, SemanticModel model)
    {
        var type = model.GetTypeInfo(expression).Type is { } found ? Unwrapped(found) : null;

        if (type is not null && IsCustomResult(type))
            return [new Found(200, type)];

        AddError(expression.GetLocation(), $"can't tell what '{expression}' responds with. Return a Results, TypedResults or ApiResult call directly.");
        return [];
    }

    // A reassigned local could hold something else by the time it's returned.
    private static ExpressionSyntax? InitializerOf(IdentifierNameSyntax identifier, SemanticModel model)
    {
        if (model.GetSymbolInfo(identifier).Symbol is not ILocalSymbol local
            || local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not VariableDeclaratorSyntax { Initializer.Value: { } initializer } declarator)
            return null;

        var isReassigned = declarator.Ancestors().OfType<MemberDeclarationSyntax>().First()
            .DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Any(assignment => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left).Symbol, local));

        return isReassigned ? null : initializer;
    }

    private bool IsCustomResult(ITypeSymbol type) =>
        type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, _customResult));

    private static ITypeSymbol Unwrapped(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Task" or "ValueTask", TypeArguments.Length: 1 } task ? task.TypeArguments[0] : type;

    // False for a type parameter or an unresolved type, at any depth.
    private static bool IsClosed(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol or IErrorTypeSymbol => false,
        IArrayTypeSymbol array => IsClosed(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.All(IsClosed),
        _ => true,
    };

    private string StatusConstantFor(int status) =>
        _statusConstants.TryGetValue(status, out var name) ? $"StatusCodes.{name}" : status.ToString();

    private static Dictionary<int, string> ReadStatusConstants(CSharpCompilation compilation)
    {
        var constants = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Http.StatusCodes")?.GetMembers().OfType<IFieldSymbol>() ?? [];

        return constants
            .Where(field => field.ConstantValue is int)
            .GroupBy(field => (int)field.ConstantValue!)
            .ToDictionary(group => group.Key, group => group.Select(field => field.Name).Order(StringComparer.Ordinal).First());
    }

    private static void AddHandler(Dictionary<ITypeSymbol, IMethodSymbol> handlers, INamedTypeSymbol type, INamedTypeSymbol implemented, string methodName, ITypeSymbol key)
    {
        var member = implemented.GetMembers(methodName).FirstOrDefault();

        if (member is not null && type.FindImplementationForInterfaceMember(member) is IMethodSymbol method)
            handlers[key] = method;
    }

    private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
    {
        foreach (var type in ns.GetTypeMembers().SelectMany(WithNested))
            yield return type;

        foreach (var child in ns.GetNamespaceMembers().SelectMany(AllTypes))
            yield return child;
    }

    private static IEnumerable<INamedTypeSymbol> WithNested(INamedTypeSymbol type) =>
        type.GetTypeMembers().SelectMany(WithNested).Prepend(type);

    private void AddError(Location location, string message)
    {
        var span = location.GetLineSpan();
        var start = span.StartLinePosition;

        _errors.Add(location == Location.None
            ? $"error ELG005: {message}"
            : $"{span.Path}({start.Line + 1},{start.Character + 1}): error ELG005: {message}");
    }

    private readonly record struct Found(int Status, ITypeSymbol? Body, bool IsProblem = false);
}
