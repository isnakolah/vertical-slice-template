using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace VerticalSlice.Generator;

/// <summary>
/// Keeps failure a value on a request's path (VerticalSlice.Kernel/Errors). "On the path" means a request handler, a notification
/// handler, a pipeline step, an endpoint filter, or any method that returns an <c>Outcome</c>/<c>Errors</c>, unless it
/// or its type is marked <c>[ErrorAdapter]</c>: an adapter is the one place an exception from code the app doesn't own
/// is caught and turned into an error. Lookups that hide a miss as null (ET0012) are kept out of feature code as well,
/// and so are HTTP results (ET0013): a handler returns a value, and the endpoint writer decides how it's sent.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ErrorsAsValuesAnalyzer : DiagnosticAnalyzer
{
    private const string Category = "ErrorHandling";
    private const string Kernel = ErrorTypes.Namespace;

    public static readonly DiagnosticDescriptor HandlerWithoutOutcome = new(
        "ET0007",
        "Request handler must return an Outcome",
        "'{0}' returns '{1}'; return Outcome<T, ...> listing the errors it can fail with, so the compiler and the API documentation see every failure",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor ThrowOnRequestPath = new(
        "ET0008",
        "Failure thrown instead of returned",
        "'{0}' throws; return an error value instead, adding it to the Outcome (only UnreachableException may be thrown, for a state the code rules out)",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor CatchOnRequestPath = new(
        "ET0009",
        "Exception caught outside an adapter",
        "'{0}' catches; call an adapter that returns errors (such as SaveChangesOrErrorAsync), or move the catch into a member marked [ErrorAdapter]",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor ThrowingCall = new(
        "ET0010",
        "Call that reports failure by throwing",
        "'{0}' throws when it fails; use '{1}', which returns the failure as an error",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NullableLookup = new(
        "ET0012",
        "Lookup that hides a miss as null or default",
        "'{0}' returns null or default when nothing matches; use '{1}', which returns the miss as an error the caller names and checks",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor ValidatedWithoutInvalid = new(
        "ET0011",
        "Validated request's outcome must list RequestErrors.Invalid",
        "'{0}' has rules, so it can be answered with RequestErrors.Invalid, over HTTP and in-process; add it to the Outcome",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor HttpResultInFeature = new(
        "ET0013",
        "Feature code builds an HTTP result",
        "'{0}' builds an HTTP response in feature code; return the value (or Done for no body) and let the route attribute decide the status, headers and body",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    // ASP.NET's result factories. Only the endpoint writer's generated code and Common/ infrastructure may call them.
    private static readonly ImmutableHashSet<string> HttpResultFactories = ImmutableHashSet.Create(
        "Microsoft.AspNetCore.Http.Results",
        "Microsoft.AspNetCore.Http.TypedResults");

    // What to call instead: each one returns its failure.
    private static readonly ImmutableDictionary<string, string> Replacements = new System.Collections.Generic.Dictionary<string, string>
    {
        ["SaveChanges"] = "SaveChangesOrErrorAsync",
        ["SaveChangesAsync"] = "SaveChangesOrErrorAsync",
        ["First"] = "FirstOrErrorAsync",
        ["FirstAsync"] = "FirstOrErrorAsync",
        ["Single"] = "FirstOrErrorAsync",
        ["SingleAsync"] = "FirstOrErrorAsync",
        ["Last"] = "OrderByDescending, then FirstOrError (in memory) or FirstOrErrorAsync (in SQL)",
        ["LastAsync"] = "OrderByDescending, then FirstOrErrorAsync",
        ["ElementAt"] = "a list pattern, or Skip, then FirstOrError",
    }.ToImmutableDictionary();

    // IDistributedCache throws when its store (Redis, SQL Server) is down, and its reads return null on a miss. Every
    // call goes through CacheOutcomeExtensions, anywhere in the app but that adapter: the store is swapped by
    // configuration, so code that's safe on the in-memory cache today can fault on Redis tomorrow.
    private static readonly ImmutableHashSet<string> CacheTypes = ImmutableHashSet.Create(
        "Microsoft.Extensions.Caching.Distributed.IDistributedCache",
        "Microsoft.Extensions.Caching.Distributed.DistributedCacheExtensions");

    private static readonly ImmutableDictionary<string, string> CacheReplacements = new System.Collections.Generic.Dictionary<string, string>
    {
        ["Get"] = "GetStringOrErrorAsync",
        ["GetAsync"] = "GetStringOrErrorAsync",
        ["GetString"] = "GetStringOrErrorAsync",
        ["GetStringAsync"] = "GetStringOrErrorAsync",
        ["Set"] = "SetStringOrErrorAsync",
        ["SetAsync"] = "SetStringOrErrorAsync",
        ["SetString"] = "SetStringOrErrorAsync",
        ["SetStringAsync"] = "SetStringOrErrorAsync",
        ["Remove"] = "RemoveOrErrorAsync",
        ["RemoveAsync"] = "RemoveOrErrorAsync",
        ["Refresh"] = "GetStringOrErrorAsync, which slides the expiry as it reads",
        ["RefreshAsync"] = "GetStringOrErrorAsync, which slides the expiry as it reads",
    }.ToImmutableDictionary();

    // Lookups whose miss is a null or a default, and what returns it as an error instead.
    private static readonly ImmutableDictionary<string, string> Lookups = new System.Collections.Generic.Dictionary<string, string>
    {
        ["FirstOrDefault"] = "FirstOrError (in memory) or FirstOrErrorAsync (in SQL)",
        ["FirstOrDefaultAsync"] = "FirstOrErrorAsync",
        ["SingleOrDefault"] = "FirstOrError (in memory) or FirstOrErrorAsync (in SQL)",
        ["SingleOrDefaultAsync"] = "FirstOrErrorAsync",
        ["LastOrDefault"] = "OrderByDescending, then FirstOrError (in memory) or FirstOrErrorAsync (in SQL)",
        ["LastOrDefaultAsync"] = "OrderByDescending, then FirstOrErrorAsync",
        ["ElementAtOrDefault"] = "a list pattern, or Skip, then FirstOrError",
        ["Find"] = "FirstOrErrorAsync",
        ["FindAsync"] = "FirstOrErrorAsync",
    }.ToImmutableDictionary();

    private static readonly ImmutableHashSet<string> QueryContainers = ImmutableHashSet.Create(
        "System.Linq.Enumerable",
        "System.Linq.Queryable",
        "Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(HandlerWithoutOutcome, ThrowOnRequestPath, CatchOnRequestPath, ThrowingCall, ValidatedWithoutInvalid, NullableLookup, HttpResultInFeature);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(start =>
        {
            Compilation compilation = start.Compilation;

            if (compilation.GetTypeByMetadataName(ErrorTypes.Error) is null)
                return;

            Scope scope = new Scope(
                compilation.GetTypeByMetadataName(Kernel + ".IRequestHandler`2"),
                compilation.GetTypeByMetadataName(Kernel + ".INotificationHandler`1"),
                compilation.GetTypeByMetadataName(Kernel + ".IPipelineStep`2"),
                compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Http.IEndpointFilter"),
                compilation.GetTypeByMetadataName(Kernel + ".ErrorAdapterAttribute"),
                compilation.GetTypeByMetadataName("System.Diagnostics.UnreachableException"),
                compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.DbContext"),
                compilation.GetTypeByMetadataName(Kernel + ".IViewModel`1"),
                compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.DbSet`1"),
                compilation.GetTypeByMetadataName("System.Linq.Expressions.Expression`1"));

            // ValidatedTypes caches as it goes and isn't thread-safe; one per compilation, used under a lock.
            ValidatedTypes validated = new ValidatedTypes(compilation);
            INamedTypeSymbol? invalid = compilation.GetTypeByMetadataName(Kernel + ".RequestErrors+Invalid");

            start.RegisterSymbolAction(ctx => AnalyzeHandler(ctx, scope, validated, invalid), SymbolKind.NamedType);
            start.RegisterOperationAction(ctx => AnalyzeThrow(ctx, scope), OperationKind.Throw);
            start.RegisterOperationAction(ctx => AnalyzeTry(ctx, scope), OperationKind.Try);
            start.RegisterOperationAction(ctx => AnalyzeInvocation(ctx, scope), OperationKind.Invocation);
        });
    }

    private static void AnalyzeHandler(SymbolAnalysisContext context, Scope scope, ValidatedTypes validated, INamedTypeSymbol? invalid)
    {
        INamedTypeSymbol type = (INamedTypeSymbol)context.Symbol;

        if (scope.RequestHandler is null || type.IsAbstract || type.TypeKind != TypeKind.Class)
            return;

        foreach (INamedTypeSymbol handler in type.AllInterfaces.Where(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, scope.RequestHandler)))
        {
            ITypeSymbol response = handler.TypeArguments[1];

            if (!ErrorTypes.IsOutcome(response))
            {
                context.ReportDiagnostic(Diagnostic.Create(HandlerWithoutOutcome, type.Locations.FirstOrDefault(), type.Name, response.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
                continue;
            }

            if (invalid is null || handler.TypeArguments[0] is not INamedTypeSymbol request)
                continue;

            bool hasRules;

            lock (validated)
                hasRules = validated.IsValidated(request);

            if (hasRules && !((INamedTypeSymbol)response).TypeArguments.Skip(1).Any(error => SymbolEqualityComparer.Default.Equals(error, invalid)))
                context.ReportDiagnostic(Diagnostic.Create(ValidatedWithoutInvalid, type.Locations.FirstOrDefault(), request.Name));
        }
    }

    private static void AnalyzeThrow(OperationAnalysisContext context, Scope scope)
    {
        IThrowOperation thrown = (IThrowOperation)context.Operation;

        // `throw;` only appears in a catch, which ET0009 already reports.
        if (thrown.Exception is null || !scope.IsOnRequestPath(context.ContainingSymbol))
            return;

        ITypeSymbol? exception = (thrown.Exception is IConversionOperation conversion ? conversion.Operand : thrown.Exception).Type;

        if (scope.Unreachable is not null && SymbolEqualityComparer.Default.Equals(exception, scope.Unreachable))
            return;

        context.ReportDiagnostic(Diagnostic.Create(ThrowOnRequestPath, thrown.Syntax.GetLocation(), MemberName(context.ContainingSymbol)));
    }

    private static void AnalyzeTry(OperationAnalysisContext context, Scope scope)
    {
        ITryOperation attempt = (ITryOperation)context.Operation;

        if (attempt.Catches.IsEmpty || !scope.IsOnRequestPath(context.ContainingSymbol))
            return;

        foreach (ICatchClauseOperation clause in attempt.Catches)
            context.ReportDiagnostic(Diagnostic.Create(CatchOnRequestPath, clause.Syntax.GetLocation(), MemberName(context.ContainingSymbol)));
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, Scope scope)
    {
        IInvocationOperation invocation = (IInvocationOperation)context.Operation;
        IMethodSymbol method = invocation.TargetMethod;

        if (HttpResultFactories.Contains(method.ContainingType.ToDisplayString()))
        {
            if (scope.IsFeatureCode(context.ContainingSymbol))
                context.ReportDiagnostic(Diagnostic.Create(HttpResultInFeature, invocation.Syntax.GetLocation(), $"{method.ContainingType.Name}.{method.Name}"));

            return;
        }

        if (CacheTypes.Contains(method.ContainingType.OriginalDefinition.ToDisplayString()))
        {
            if (CacheReplacements.TryGetValue(method.Name, out string? cacheReplacement) && !scope.IsInAdapter(context.ContainingSymbol))
                context.ReportDiagnostic(Diagnostic.Create(ThrowingCall, invocation.Syntax.GetLocation(), method.Name, cacheReplacement));

            return;
        }

        if (Lookups.TryGetValue(method.Name, out string? lookup))
        {
            AnalyzeLookup(context, scope, invocation, lookup);
            return;
        }

        if (!Replacements.TryGetValue(method.Name, out string? replacement) || !scope.IsOnRequestPath(context.ContainingSymbol))
            return;

        bool throws = method.Name.StartsWith("SaveChanges", System.StringComparison.Ordinal)
            ? scope.SavesThroughEf(method.ContainingType)
            : QueryContainers.Contains(method.ContainingType.ToDisplayString());

        if (throws)
            context.ReportDiagnostic(Diagnostic.Create(ThrowingCall, invocation.Syntax.GetLocation(), method.Name, replacement));
    }

    // FirstOrDefault and the like in feature code, or anywhere on a request's path. Not inside a lambda that becomes
    // an expression tree (that's SQL, where no row is a null column the projection shapes), and not in a view model,
    // whose mapping turns "no row" into the member's empty value by design.
    private static void AnalyzeLookup(OperationAnalysisContext context, Scope scope, IInvocationOperation invocation, string replacement)
    {
        IMethodSymbol method = invocation.TargetMethod;

        bool isLookup = method.Name.StartsWith("Find", System.StringComparison.Ordinal)
            ? scope.IsDbContext(method.ContainingType) || scope.IsDbSet(method.ContainingType)
            : QueryContainers.Contains(method.ContainingType.ToDisplayString());

        if (!isLookup || !scope.IsFeatureCode(context.ContainingSymbol) || scope.IsInExpressionTree(invocation))
            return;

        context.ReportDiagnostic(Diagnostic.Create(NullableLookup, invocation.Syntax.GetLocation(), method.Name, replacement));
    }

    private static string MemberName(ISymbol symbol) =>
        Member(symbol) is { } member ? $"{member.ContainingType?.Name}.{member.Name}" : symbol.Name;

    // A lambda or local function belongs to the member that declares it.
    private static ISymbol? Member(ISymbol? symbol)
    {
        while (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction })
            symbol = symbol.ContainingSymbol;

        return symbol;
    }

    private sealed class Scope(
        INamedTypeSymbol? requestHandler,
        INamedTypeSymbol? notificationHandler,
        INamedTypeSymbol? pipelineStep,
        INamedTypeSymbol? endpointFilter,
        INamedTypeSymbol? adapter,
        INamedTypeSymbol? unreachable,
        INamedTypeSymbol? dbContext,
        INamedTypeSymbol? viewModel,
        INamedTypeSymbol? dbSet,
        INamedTypeSymbol? expressionTree)
    {
        public INamedTypeSymbol? RequestHandler { get; } = requestHandler;
        public INamedTypeSymbol? Unreachable { get; } = unreachable;

        /// <summary>Whether the code is in a member, or a type, marked <c>[ErrorAdapter]</c>.</summary>
        public bool IsInAdapter(ISymbol? symbol) =>
            Member(symbol) is { } member && (IsAdapter(member) || IsAdapter(member.ContainingType));

        public bool IsOnRequestPath(ISymbol? symbol)
        {
            ISymbol? member = Member(symbol);

            if (member is null || IsAdapter(member) || IsAdapter(member.ContainingType))
                return false;

            return ReturnsErrors(member) || IsPathType(member.ContainingType);
        }

        // On a request's path, or anywhere in a feature (a namespace with a Features segment), but not an adapter or
        // a view model.
        public bool IsFeatureCode(ISymbol? symbol)
        {
            ISymbol? member = Member(symbol);

            if (member is null || IsAdapter(member) || IsAdapter(member.ContainingType) || IsViewModel(member.ContainingType))
                return false;

            return IsOnRequestPath(member)
                || (member.ContainingNamespace?.ToDisplayString() ?? "").Split('.').Any(segment => segment.StartsWith("Features", System.StringComparison.Ordinal));
        }

        public bool IsInExpressionTree(IOperation operation)
        {
            if (expressionTree is null || operation.SemanticModel is not { } model)
                return false;

            foreach (AnonymousFunctionExpressionSyntax lambda in operation.Syntax.Ancestors().OfType<AnonymousFunctionExpressionSyntax>())
            {
                if (model.GetTypeInfo(lambda).ConvertedType is INamedTypeSymbol converted
                    && SymbolEqualityComparer.Default.Equals(converted.OriginalDefinition, expressionTree))
                    return true;
            }

            return false;
        }

        public bool IsDbSet(INamedTypeSymbol? type) =>
            dbSet is not null && type is not null && ErrorTypes.IsOrInheritsFrom(type.OriginalDefinition, dbSet);

        private bool IsViewModel(INamedTypeSymbol? type) =>
            viewModel is not null && type is not null && type.AllInterfaces.Any(i => Is(i, viewModel));

        public bool IsDbContext(INamedTypeSymbol? type) =>
            dbContext is not null && ErrorTypes.IsOrInheritsFrom(type, dbContext);

        // Whose SaveChanges throws: EF's DbContext or, in a project that uses EF Core, an interface standing in for one
        // (such as an app's IApplicationDbContext), whose SaveChanges is EF's underneath. Recognised without naming any
        // app's types, so the same analyzer serves every app.
        public bool SavesThroughEf(INamedTypeSymbol? type) =>
            IsDbContext(type) || (dbContext is not null && type is { TypeKind: TypeKind.Interface });

        private bool IsAdapter(ISymbol? symbol) =>
            adapter is not null && symbol is not null
            && symbol.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, adapter));

        private bool IsPathType(INamedTypeSymbol? type)
        {
            for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
            {
                if (current.AllInterfaces.Any(i =>
                        Is(i, RequestHandler) || Is(i, notificationHandler) || Is(i, pipelineStep) || Is(i, endpointFilter)))
                    return true;
            }

            return false;
        }

        private static bool Is(INamedTypeSymbol candidate, INamedTypeSymbol? target) =>
            target is not null && SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, target);

        // Outcome<...>, Errors<...> or a nullable Errors, directly or in a Task/ValueTask.
        private static bool ReturnsErrors(ISymbol member)
        {
            ITypeSymbol? type = member switch
            {
                IMethodSymbol method => method.ReturnType,
                IPropertySymbol property => property.Type,
                _ => null,
            };

            if (type is INamedTypeSymbol { Name: "Task" or "ValueTask", TypeArguments.Length: 1 } task)
                type = task.TypeArguments[0];

            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
                type = nullable.TypeArguments[0];

            return ErrorTypes.IsOutcome(type) || ErrorTypes.IsGeneric(type, ErrorTypes.Errors);
        }
    }
}
