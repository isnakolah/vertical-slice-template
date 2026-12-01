using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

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
    private readonly Dictionary<ITypeSymbol, INamedTypeSymbol> _handlerOutcomes = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, IMethodSymbol> _exceptionHandlers = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<int, string> _statusConstants;
    private readonly Func<TypeFacts, bool> _hasRules;
    private readonly INamedTypeSymbol? _validationProblem;
    private readonly INamedTypeSymbol? _pipeline;
    private readonly INamedTypeSymbol? _apiResponse;
    private readonly INamedTypeSymbol? _httpResult;
    private readonly HashSet<ISymbol> _following = new(SymbolEqualityComparer.Default);
    private readonly List<string> _errors = [];

    /// <param name="hasRules">Whether the request's endpoint gets the validation filter, for requests with rules.</param>
    public ResponseAnalyzer(CSharpCompilation compilation, Func<TypeFacts, bool> hasRules)
    {
        _compilation = compilation;
        _hasRules = hasRules;
        _validationProblem = compilation.GetTypeByMetadataName(WellKnownNames.HttpValidationProblemDetails);
        _pipeline = compilation.GetTypeByMetadataName(WellKnownNames.RequestPipeline2);
        _apiResponse = compilation.GetTypeByMetadataName(WellKnownNames.ApiResponse1);
        _httpResult = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Http.IResult");

        _customResult = compilation.GetTypeByMetadataName(WellKnownNames.CustomResult1);
        _request = compilation.GetTypeByMetadataName(WellKnownNames.Request);
        _statusConstants = ReadStatusConstants(compilation);

        INamedTypeSymbol? requestHandler = compilation.GetTypeByMetadataName(WellKnownNames.RequestHandler2);
        INamedTypeSymbol? exceptionHandler = compilation.GetTypeByMetadataName(WellKnownNames.ExceptionHandler);

        // Ordinal, as the generated registrations are. When two handlers cover one exception the
        // last registered wins in DI, so the last one here is the one that really responds.
        IOrderedEnumerable<INamedTypeSymbol> concreteTypes = AllTypes(compilation.Assembly.GlobalNamespace)
            .Where(type => type is { TypeKind: TypeKind.Class, IsAbstract: false })
            .OrderBy(type => type.ToDisplayString(), StringComparer.Ordinal);

        foreach (INamedTypeSymbol? type in concreteTypes)
        {
            foreach (INamedTypeSymbol implemented in type.AllInterfaces)
            {
                if (SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, requestHandler))
                {
                    AddHandler(_requestHandlers, type, implemented, "HandleAsync", implemented);

                    // A plain request's handler declares its Outcome<...>: the single source of truth for it.
                    if (implemented.TypeArguments[1] is INamedTypeSymbol outcome && ErrorTypes.IsOutcome(outcome))
                        _handlerOutcomes[implemented.TypeArguments[0]] = outcome;
                }
                else if (SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, exceptionHandler))
                    AddHandler(_exceptionHandlers, type, implemented, "HandleAsync", implemented.TypeArguments[0]);
            }
        }
    }

    /// <summary>Problems that stop the responses being known, as MSBuild-format error lines.</summary>
    public IReadOnlyList<string> Errors => _errors;

    public ProducedResponse[] Analyze(TypeFacts request)
    {
        string? declared = request.Implementing(WellKnownNames.Request).FirstOrDefault()?.FirstArgument ?? OutcomeOf(request)?.Type;

        if (declared is null)
            return [];

        List<Found> responses = new List<Found>();
        INamedTypeSymbol? symbol = _compilation.GetTypeByMetadataName(request.ClrFullName);

        if (symbol is null || HandlerOf(symbol) is not { } handler)
        {
            AddError(request.Location.ToLocation(), $"no handler for '{request.Name}' returns the response it declares, so its pipeline has nothing to call");
            return [];
        }

        if (ErrorTypes.IsOutcomeDisplay(declared))
        {
            // The declared type says it all, so the handler's code isn't read. Each error's problem response is added
            // at startup by ProducesErrors<TOutcome>(), from the same Error -> status mapping that writes it.
            if (OutcomeSuccessOf(OutcomeSymbolOf(symbol), request) is not { } success)
                return [];

            responses.AddRange(success);
        }
        else
        {
            // These types report their own success metadata to ASP.NET, so stating it again would only duplicate it.
            // Their failures still need documenting.
            bool reportsOwnSuccess = declared.StartsWith(HttpResultsPrefix, StringComparison.Ordinal);

            responses.AddRange(OfMethod(handler).Where(found => !reportsOwnSuccess || found.Status >= 400));
        }

        int ownCount = responses.Count;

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

    /// <summary>
    /// The success response of a request whose handler declares an <c>Outcome&lt;T, ...&gt;</c>, by what <c>T</c> is:
    /// <list type="bullet">
    /// <item>an ASP.NET result, such as <c>CreatedAtRoute&lt;ApiResponse&lt;T&gt;&gt;</c> or <c>Ok</c>: nothing to add,
    /// because the endpoint's <c>Results&lt;T, ProblemHttpResult&gt;</c> reports its metadata to ASP.NET;</item>
    /// <item>one of the app's results, such as <c>PaginatedApiResponse&lt;T&gt;</c>: a 200 with that body;</item>
    /// <item>any other class: a 200 with <c>ApiResponse&lt;T&gt;</c>, the envelope the endpoint wraps it in.</item>
    /// </list>
    /// Null, with an error reported, for a value the endpoint can't send.
    /// </summary>
    private IEnumerable<Found>? OutcomeSuccessOf(INamedTypeSymbol? outcome, TypeFacts facts)
    {
        if (!ErrorTypes.IsOutcome(outcome) || _apiResponse is null || outcome!.TypeArguments[0] is not { IsReferenceType: true } value)
        {
            AddError(facts.Location.ToLocation(), $"the success value of '{facts.Name}''s Outcome must be a class, to be sent as ApiResponse<T>");
            return null;
        }

        if (IsCustomResult(value))
            return [new Found(200, value)];

        if (IsHttpResult(value))
            return [];

        return [new Found(200, _apiResponse.Construct(value))];
    }

    private bool IsHttpResult(ITypeSymbol type) =>
        _httpResult is not null && type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, _httpResult));

    // Responses from the endpoint filters around the handler, read from the same exception handlers
    // that write them. A request's own 401 already covers [Authorize], which has no body to add.
    private IEnumerable<Found> SharedResponses(TypeFacts request, List<Found> ownResponses)
    {
        // An outcome lists RequestErrors.Invalid (ET0011), so ProducesErrors documents its 400 with the code.
        if (_hasRules(request) && OutcomeOf(request) is null)
            yield return new Found(400, _validationProblem, IsProblem: true);

        if (request.RequiresAuthorization && ownResponses.All(found => found.Status != 401))
            yield return new Found(401, null);

        // Any endpoint can fault, and GeneralExceptionHandler answers with ServerErrors.Unexpected. An Outcome's
        // ProducesErrors documents that 500 together with the outcome's own (PersistenceErrors.SaveFailed), so it's
        // only added here for an endpoint without one.
        if (OutcomeOf(request) is null)
            yield return new Found(500, _compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.ProblemDetails"), IsProblem: true);
    }

    private IEnumerable<Found> OfExceptionHandler(string exceptionName)
    {
        INamedTypeSymbol? exception = _compilation.GetTypeByMetadataName(exceptionName);

        if (exception is not null && _exceptionHandlers.TryGetValue(exception, out IMethodSymbol? handler))
            return OfMethod(handler);

        AddError(Location.None, $"no exception handler found for '{exceptionName}', so its response can't be documented");
        return [];
    }

    private IEnumerable<Found> OfMethod(IMethodSymbol method)
    {
        IMethodSymbol definition = method.OriginalDefinition;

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
        SemanticModel model = _compilation.GetSemanticModel(declaration.SyntaxTree);

        if (declaration.ExpressionBody is { } arrow)
            foreach (Found found in Classify(arrow.Expression, model))
                yield return found;

        // A lambda's returns and throws belong to the lambda, and may never reach the response.
        IEnumerable<SyntaxNode> nodes = declaration.DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax));

        foreach (SyntaxNode node in nodes)
        {
            IEnumerable<Found> results = node switch
            {
                ReturnStatementSyntax { Expression: { } returned } => Classify(returned, model),
                ThrowStatementSyntax { Expression: { } thrown } => OfThrow(thrown, model),
                ThrowExpressionSyntax throwExpression => OfThrow(throwExpression.Expression, model),
                _ => [],
            };

            foreach (Found found in results)
                yield return found;
        }
    }

    // Only the exact type counts, because ExceptionHandlingFilter looks handlers up by exact type.
    // A throw caught in the same method doesn't reach that filter, so it isn't a response.
    private IEnumerable<Found> OfThrow(ExpressionSyntax thrown, SemanticModel model)
    {
        bool isCaughtLocally = thrown.Ancestors()
            .OfType<TryStatementSyntax>()
            .Any(attempt => attempt.Catches.Count > 0 && attempt.Block.Span.Contains(thrown.Span));

        return !isCaughtLocally
               && model.GetTypeInfo(thrown).Type is { } type
               && _exceptionHandlers.TryGetValue(type, out IMethodSymbol? handler)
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

        if (method.Name == "SendAsync" && invocation.ArgumentList.Arguments.Count > 0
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

        IEnumerable<Found> responses = OfMethod(method);

        if (!method.IsGenericMethod)
            return responses;

        // The body of ApiResult.NotFound<T> says ApiResponse<T>; the call says which T. A call that
        // didn't bind says nothing, but it's being returned, so the enclosing method's type does.
        ITypeSymbol closed = Unwrapped(method.ReturnType);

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
        SymbolInfo info = model.GetSymbolInfo(invocation);

        if (info.Symbol is IMethodSymbol bound)
            return bound;

        int count = invocation.ArgumentList.Arguments.Count;

        IMethodSymbol[] fitting = info.CandidateSymbols
            .OfType<IMethodSymbol>()
            .Where(method => method.Parameters.Length >= count && method.Parameters.Count(parameter => !parameter.IsOptional) <= count)
            .ToArray();

        return fitting.Length == 1 ? fitting[0] : null;
    }

    private IEnumerable<Found> OfFrameworkResult(InvocationExpressionSyntax invocation, IMethodSymbol method, SemanticModel model)
    {
        if (method.Name == "Problem")
            return OfProblem(invocation, model);

        if (!FrameworkResultStatuses.TryGetValue(method.Name, out int status))
        {
            AddError(invocation.GetLocation(), $"'{method.ContainingType.Name}.{method.Name}' isn't a result the endpoint writer can document");
            return [];
        }

        return [new Found(status, method.IsGenericMethod ? method.TypeArguments[0] : null)];
    }

    // Results.Problem takes its status from a ProblemDetails or a statusCode argument, or defaults to 500.
    private IEnumerable<Found> OfProblem(InvocationExpressionSyntax invocation, SemanticModel model)
    {
        INamedTypeSymbol? body = _compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.ProblemDetails");
        System.Collections.Immutable.ImmutableArray<IArgumentOperation> arguments = model.GetOperation(invocation) is IInvocationOperation operation ? operation.Arguments : [];

        IOperation? status = arguments.FirstOrDefault(argument => argument.Parameter?.Name == "statusCode")?.Value
                     ?? arguments.Select(argument => argument.Value)
                         .OfType<IObjectCreationOperation>()
                         .SelectMany(creation => creation.Initializer?.Initializers ?? [])
                         .OfType<ISimpleAssignmentOperation>()
                         .FirstOrDefault(assignment => assignment.Target is IPropertyReferenceOperation { Property.Name: "Status" })?.Value;

        // Both are int?, so a constant arrives wrapped in a conversion.
        IOperation? unwrapped = status is IConversionOperation conversion ? conversion.Operand : status;

        return [new Found(unwrapped?.ConstantValue is { HasValue: true, Value: int code } ? code : 500, body, IsProblem: true)];
    }

    private IEnumerable<Found> OfSend(InvocationExpressionSyntax invocation, SemanticModel model)
    {
        ITypeSymbol? sent = model.GetTypeInfo(invocation.ArgumentList.Arguments[0].Expression).Type;

        return sent is not null && HandlerOf(sent) is { } handler
            ? OfMethod(handler)
            : OfStaticType(invocation, model);
    }

    // A pipeline calls the IRequestHandler<TRequest, TResponse> closed over the response the request
    // declares, so a handler for the same request with another response type never runs.
    private IMethodSymbol? HandlerOf(ITypeSymbol request)
    {
        ITypeSymbol? response = DeclaredResponseOf(request) ?? _handlerOutcomes.GetValueOrDefault(request);
        INamedTypeSymbol? handler = _compilation.GetTypeByMetadataName(WellKnownNames.RequestHandler2);

        if (response is null || handler is null)
            return null;

        return _requestHandlers.GetValueOrDefault(handler.Construct(request, response));
    }

    /// <summary>
    /// The <c>Outcome&lt;...&gt;</c> a request's handler declares, as fully qualified source text, and whether its
    /// success value is already a result to send as it is; null when the request declares its own response with
    /// <c>IRequest&lt;TResponse&gt;</c>.
    /// </summary>
    public HandlerOutcome? OutcomeOf(TypeFacts request)
    {
        INamedTypeSymbol? symbol = _compilation.GetTypeByMetadataName(request.ClrFullName);

        if (symbol is null || DeclaredResponseOf(symbol) is not null || _handlerOutcomes.GetValueOrDefault(symbol) is not { } outcome)
            return null;

        bool successIsResult = outcome.TypeArguments.Length > 0 && IsHttpResult(outcome.TypeArguments[0]);

        return new HandlerOutcome(outcome.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), successIsResult);
    }

    private ITypeSymbol? DeclaredResponseOf(ITypeSymbol request) =>
        request.AllInterfaces.FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, _request))?.TypeArguments[0];

    private INamedTypeSymbol? OutcomeSymbolOf(ITypeSymbol request) =>
        (DeclaredResponseOf(request) ?? _handlerOutcomes.GetValueOrDefault(request)) as INamedTypeSymbol;

    private IEnumerable<Found> OfCreation(BaseObjectCreationExpressionSyntax creation, SemanticModel model)
    {
        if (model.GetOperation(creation) is not IObjectCreationOperation { Type: { } type } operation || !IsCustomResult(type))
            return OfStaticType(creation, model);

        IArgumentOperation? statusCode = operation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == "statusCode");

        if (statusCode is null)
            return [new Found(200, type)];

        // ApiResponse writes a failure as ProblemDetails, with field errors when it's given some.
        if (statusCode.Value.ConstantValue is { HasValue: true, Value: int failure and >= 400 })
        {
            bool hasFieldErrors = operation.Initializer?.Initializers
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
        ITypeSymbol? type = model.GetTypeInfo(expression).Type is { } found ? Unwrapped(found) : null;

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

        bool isReassigned = declarator.Ancestors().OfType<MemberDeclarationSyntax>().First()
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
        _statusConstants.TryGetValue(status, out string? name) ? $"StatusCodes.{name}" : status.ToString();

    private static Dictionary<int, string> ReadStatusConstants(CSharpCompilation compilation)
    {
        IEnumerable<IFieldSymbol> constants = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Http.StatusCodes")?.GetMembers().OfType<IFieldSymbol>() ?? [];

        return constants
            .Where(field => field.ConstantValue is int)
            .GroupBy(field => (int)field.ConstantValue!)
            .ToDictionary(group => group.Key, group => group.Select(field => field.Name).Order(StringComparer.Ordinal).First());
    }

    private static void AddHandler(Dictionary<ITypeSymbol, IMethodSymbol> handlers, INamedTypeSymbol type, INamedTypeSymbol implemented, string methodName, ITypeSymbol key)
    {
        ISymbol? member = implemented.GetMembers(methodName).FirstOrDefault();

        if (member is not null && type.FindImplementationForInterfaceMember(member) is IMethodSymbol method)
            handlers[key] = method;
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

        _errors.Add(location == Location.None
            ? $"error ELG005: {message}"
            : $"{span.Path}({start.Line + 1},{start.Character + 1}): error ELG005: {message}");
    }

    private readonly record struct Found(int Status, ITypeSymbol? Body, bool IsProblem = false);
}

/// <summary>
/// The outcome a request's handler declares, as source text. <paramref name="SuccessIsResult"/> is true when its success
/// value is already an <c>IResult</c> (<c>CreatedAtRoute&lt;...&gt;</c>, <c>PaginatedApiResponse&lt;T&gt;</c>, <c>Ok</c>)
/// and is sent as it is; otherwise the endpoint wraps it in <c>ApiResponse&lt;T&gt;</c>.
/// </summary>
public sealed record HandlerOutcome(string Type, bool SuccessIsResult);
