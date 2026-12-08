using System.Collections.Immutable;
using System.Threading;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace VerticalSlice.Generator;

/// <summary>
/// Closes the gaps the compiler leaves in exhaustive error handling (VerticalSlice.Kernel/Errors). "Over errors" means a switch
/// whose input is an <c>Error</c>, an <c>Errors&lt;...&gt;</c> or an <c>Outcome&lt;...&gt;</c>, nullable or not.
/// ET0005 belonged to an attribute-based design that was dropped: don't reuse the ID.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ErrorHandlingAnalyzer : DiagnosticAnalyzer
{
    private const string Category = "ErrorHandling";

    public static readonly DiagnosticDescriptor CatchAllArm = new(
        "ET0001",
        "Catch-all arm in a switch over errors",
        "'{0}' matches every remaining case, so a new error in '{1}' won't break this switch; list each error type instead",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor SwitchStatement = new(
        "ET0002",
        "Switch statement over errors",
        "Switch statements aren't checked for exhaustiveness; use a switch expression over '{0}'",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor BroadArm = new(
        "ET0003",
        "Error kind matched in a switch over an operation's errors",
        "'{0}' matches a whole error kind, so a new error of that kind in '{1}' won't break this switch; match the specific error types",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor LooseError = new(
        "ET0004",
        "Error outside an Errors container",
        "'{0}' should be nested in a static class named after its feature, such as 'TodoErrors'",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UncheckedDeconstruction = new(
        "ET0006",
        "Deconstructed outcome must be checked immediately",
        "{0}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor PassOnUnlisted = new(
        "ET0015",
        "Errors passed on to an outcome that doesn't list them",
        "'{0}' doesn't list {1}, so PassOn can't return it; add it to the outcome, or switch over the errors and map it to one the outcome lists",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(CatchAllArm, SwitchStatement, BroadArm, LooseError, UncheckedDeconstruction, PassOnUnlisted);

    private enum Governing
    {
        None,
        Hierarchy,
        Union,
    }

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.GetTypeByMetadataName(ErrorTypes.Error) is not { } error)
                return;

            start.RegisterOperationAction(ctx => AnalyzeSwitchExpression(ctx, error), OperationKind.SwitchExpression);
            start.RegisterOperationAction(ctx => AnalyzeSwitchStatement(ctx, error), OperationKind.Switch);
            start.RegisterSymbolAction(ctx => AnalyzeType(ctx, error), SymbolKind.NamedType);
            start.RegisterSyntaxNodeAction(AnalyzeDeconstruction, SyntaxKind.ExpressionStatement);
            start.RegisterOperationAction(AnalyzePassOn, OperationKind.Invocation);
        });
    }

    // `failed.PassOn<TOutcome>()` returns an Errors<...> union's error as TOutcome, through TOutcome.TryFromError,
    // which fails at run time for an error TOutcome doesn't list. This moves that failure to the build, so passing a
    // step's errors on stays as exhaustive as the switch it replaces: give the step another error and the call fails
    // here until the outcome lists it.
    private static void AnalyzePassOn(OperationAnalysisContext context)
    {
        IInvocationOperation invocation = (IInvocationOperation)context.Operation;
        IMethodSymbol method = invocation.TargetMethod;

        if (method is not { Name: "PassOn", TypeArguments.Length: 1 }
            || method.TypeArguments[0] is not INamedTypeSymbol outcome
            || !ErrorTypes.IsOutcome(outcome))
        {
            return; // A type parameter as TOutcome is checked where that generic method is called with a real outcome.
        }

        // The receiver: an Errors<...> for the union's own method, an Errors<...>? for the extension.
        ITypeSymbol? receiver = invocation.Instance?.Type ?? invocation.Arguments.FirstOrDefault()?.Value.Type;

        if (receiver is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            receiver = nullable.TypeArguments[0];

        if (receiver is not INamedTypeSymbol errors || !ErrorTypes.IsGeneric(errors, ErrorTypes.Errors))
            return;

        ImmutableArray<ITypeSymbol> passed = errors.TypeArguments;
        ImmutableArray<ITypeSymbol> listed = outcome.TypeArguments.RemoveAt(0); // The first is T, the success value.
        string outcomeName = outcome.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        Location location = invocation.Syntax.GetLocation();

        // Covered the way TryFromError matches (`case TError failure`): by the error's own type or a kind it derives
        // from. One diagnostic per missing error, as CS8509 names each missing case.
        foreach (ITypeSymbol error in passed)
        {
            bool covered = listed.Any(candidate => candidate is INamedTypeSymbol named && ErrorTypes.IsOrInheritsFrom(error, named));

            if (!covered)
            {
                string errorName = error.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                context.ReportDiagnostic(Diagnostic.Create(PassOnUnlisted, location, outcomeName, errorName));
            }
        }
    }

    // `(Todo todo, TodoErrors.NotFound? error) = outcome;` hands out the value typed as present even on failure (Go's
    // zero value), so the check is mandatory: the very next statement must be `if (error is not null) { ... }`, or one
    // naming the error, `if (error is TodoErrors.NotFound notFound) { ... }`, and must always leave (return/throw).
    // Then the value can't be read before the error is known to be null.
    private static void AnalyzeDeconstruction(SyntaxNodeAnalysisContext context)
    {
        ExpressionStatementSyntax statement = (ExpressionStatementSyntax)context.Node;

        if (statement.Expression is not AssignmentExpressionSyntax { Left: ExpressionSyntax left, Right: ExpressionSyntax right } assignment
            || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
            || !ErrorTypes.IsOutcome(context.SemanticModel.GetTypeInfo(right, context.CancellationToken).Type))
        {
            return;
        }

        if (DeconstructedNames(left) is not { Value: { } valueName } names)
            return; // The value is discarded (`(_, TError? error) = ...`), so nothing can be read too early.

        string? errorName = names.Error;

        void Report(string message) =>
            context.ReportDiagnostic(Diagnostic.Create(UncheckedDeconstruction, left.GetLocation(), message));

        if (errorName is null)
        {
            Report($"The error is discarded, so '{valueName}' may be a default value; name the error and check it");
            return;
        }

        if (NextStatement(statement) is not IfStatementSyntax check)
        {
            Report($"Check '{errorName}' right after deconstructing: the next statement must be 'if ({errorName} is not null) {{ ... return; }}'");
            return;
        }

        switch (Checks(check.Condition, errorName, context.SemanticModel, context.CancellationToken))
        {
            case Check.None:
                Report($"Check '{errorName}' right after deconstructing: the next statement must be 'if ({errorName} is not null) {{ ... return; }}'");
                return;
            case Check.PartialType:
                Report($"'{check.Condition}' doesn't cover every error '{errorName}' can hold, so '{valueName}' may be a default value; check 'if ({errorName} is not null)' and switch over it");
                return;
        }

        if (context.SemanticModel.AnalyzeControlFlow(check.Statement) is { Succeeded: true, EndPointIsReachable: true })
            Report($"'if ({check.Condition})' must leave (return or throw); otherwise '{valueName}' is read while it holds a default value");
    }

    /// <summary>Gets the value and error names of a two-part deconstruction; null for a discard.</summary>
    private static (string? Value, string? Error)? DeconstructedNames(ExpressionSyntax left)
    {
        static string? NameOf(SyntaxNode node) =>
            node switch
            {
                SingleVariableDesignationSyntax single => single.Identifier.ValueText,
                DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax single } => single.Identifier.ValueText,
                IdentifierNameSyntax { Identifier.ValueText: not "_" } identifier => identifier.Identifier.ValueText,
                _ => null, // `_`, `var _`
            };

        return left switch
        {
            DeclarationExpressionSyntax { Designation: ParenthesizedVariableDesignationSyntax { Variables.Count: 2 } parts } =>
                (NameOf(parts.Variables[0]), NameOf(parts.Variables[1])),
            TupleExpressionSyntax { Arguments.Count: 2 } tuple =>
                (NameOf(tuple.Arguments[0].Expression), NameOf(tuple.Arguments[1].Expression)),
            _ => null,
        };
    }

    private static StatementSyntax? NextStatement(StatementSyntax statement) =>
        statement.Parent switch
        {
            BlockSyntax block => block.Statements.SkipWhile(s => s != statement).Skip(1).FirstOrDefault(),
            GlobalStatementSyntax global when global.Parent is CompilationUnitSyntax unit =>
                (unit.Members.SkipWhile(m => m != global).Skip(1).FirstOrDefault() as GlobalStatementSyntax)?.Statement,
            _ => null,
        };

    private enum Check
    {
        None,
        Covers,
        PartialType,
    }

    // A null check: error is not null | error != null | null != error | error is { }
    // Or a type check naming the error: error is TodoErrors.NotFound notFound | error is TodoErrors.NotFound
    // Possibly parenthesized. A type check only covers the error when every error it can hold is of that type, which
    // is the case for a step with exactly one error; `error is A` over `Errors<A, B>?` would let a B through.
    private static Check Checks(ExpressionSyntax condition, string name, SemanticModel model, CancellationToken cancellationToken)
    {
        bool IsName(ExpressionSyntax expression) => expression is IdentifierNameSyntax id && id.Identifier.ValueText == name;

        Check ByType(ExpressionSyntax error, TypeSyntax type)
        {
            ITypeSymbol? checkedType = model.GetTypeInfo(type, cancellationToken).Type;
            ITypeSymbol? errorType = model.GetTypeInfo(error, cancellationToken).Type;

            if (errorType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
                errorType = nullable.TypeArguments[0];

            return checkedType is INamedTypeSymbol named && errorType is not null && ErrorTypes.IsOrInheritsFrom(errorType, named)
                ? Check.Covers
                : Check.PartialType;
        }

        switch (condition)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return Checks(parenthesized.Expression, name, model, cancellationToken);

            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.NotEqualsExpression):
                return (IsName(binary.Left) && binary.Right.IsKind(SyntaxKind.NullLiteralExpression))
                    || (IsName(binary.Right) && binary.Left.IsKind(SyntaxKind.NullLiteralExpression))
                    ? Check.Covers
                    : Check.None;

            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.IsExpression) && IsName(binary.Left) && binary.Right is TypeSyntax type:
                return ByType(binary.Left, type);

            case IsPatternExpressionSyntax pattern when IsName(pattern.Expression):
                return pattern.Pattern switch
                {
                    UnaryPatternSyntax { Pattern: ConstantPatternSyntax { Expression: LiteralExpressionSyntax literal } } unary
                        when unary.OperatorToken.IsKind(SyntaxKind.NotKeyword) && literal.IsKind(SyntaxKind.NullLiteralExpression) => Check.Covers,
                    RecursivePatternSyntax { Type: null, PositionalPatternClause: null, PropertyPatternClause.Subpatterns.Count: 0 } => Check.Covers,
                    DeclarationPatternSyntax { Type: TypeSyntax type } => ByType(pattern.Expression, type),
                    TypePatternSyntax { Type: TypeSyntax type } => ByType(pattern.Expression, type),
                    RecursivePatternSyntax { Type: TypeSyntax type, PositionalPatternClause: null, PropertyPatternClause: null or { Subpatterns.Count: 0 } } =>
                        ByType(pattern.Expression, type),
                    _ => Check.None,
                };

            default:
                return Check.None;
        }
    }

    private static void AnalyzeSwitchExpression(OperationAnalysisContext context, INamedTypeSymbol error)
    {
        ISwitchExpressionOperation expression = (ISwitchExpressionOperation)context.Operation;
        ITypeSymbol? input = expression.Value.Type;
        Governing governing = Classify(input, error);

        if (governing == Governing.None)
            return;

        string inputName = Unwrap(input)!.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

        foreach (ISwitchExpressionArmOperation arm in expression.Arms)
        {
            if (arm.Guard is not null)
                continue; // A guarded arm never counts toward exhaustiveness, so it can't hide a case.

            if (IsCatchAll(arm.Pattern, input, error))
            {
                context.ReportDiagnostic(Diagnostic.Create(CatchAllArm, arm.Pattern.Syntax.GetLocation(), arm.Pattern.Syntax.ToString(), inputName));
            }
            else if (governing == Governing.Union
                && MatchedType(arm.Pattern) is INamedTypeSymbol { IsSealed: false } matched
                && ErrorTypes.IsOrInheritsFrom(matched, error))
            {
                context.ReportDiagnostic(Diagnostic.Create(BroadArm, arm.Pattern.Syntax.GetLocation(), arm.Pattern.Syntax.ToString(), inputName));
            }
        }
    }

    private static void AnalyzeSwitchStatement(OperationAnalysisContext context, INamedTypeSymbol error)
    {
        ISwitchOperation statement = (ISwitchOperation)context.Operation;
        ITypeSymbol? input = statement.Value.Type;

        if (Classify(input, error) == Governing.None)
            return;

        Location location = statement.Syntax is SwitchStatementSyntax syntax ? syntax.SwitchKeyword.GetLocation() : statement.Syntax.GetLocation();
        context.ReportDiagnostic(Diagnostic.Create(SwitchStatement, location, Unwrap(input)!.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
    }

    private static void AnalyzeType(SymbolAnalysisContext context, INamedTypeSymbol error)
    {
        INamedTypeSymbol type = (INamedTypeSymbol)context.Symbol;

        if (type.IsSealed && ErrorTypes.InheritsFrom(type, error) && !IsInErrorsContainer(type))
            context.ReportDiagnostic(Diagnostic.Create(LooseError, type.Locations.FirstOrDefault(), type.Name));
    }

    private static bool IsInErrorsContainer(INamedTypeSymbol type) =>
        type.ContainingType is { IsStatic: true } container
        && container.Name.EndsWith("Errors", System.StringComparison.Ordinal);

    private static Governing Classify(ITypeSymbol? input, INamedTypeSymbol error)
    {
        ITypeSymbol? type = Unwrap(input);

        if (ErrorTypes.IsGeneric(type, ErrorTypes.Errors) || ErrorTypes.IsOutcome(type))
            return Governing.Union;

        return ErrorTypes.IsOrInheritsFrom(type, error) ? Governing.Hierarchy : Governing.None;
    }

    private static ITypeSymbol? Unwrap(ITypeSymbol? type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;

    private static bool IsCatchAll(IPatternOperation pattern, ITypeSymbol? input, INamedTypeSymbol error) =>
        pattern switch
        {
            IDiscardPatternOperation => true,
            IDeclarationPatternOperation { MatchesNull: true } => true, // `var x`
            IRecursivePatternOperation { DeconstructionSubpatterns.Length: 0, PropertySubpatterns.Length: 0 } recursive =>
                CoversInput(recursive.MatchedType, input, error),       // `{ }` or `Type { }`
            _ => MatchedType(pattern) is { } matched && CoversInput(matched, input, error),
        };

    // A type pattern catches everything when it names object, IOutcome, the input type itself, or the Error root.
    // The exception is an input that is one specific error (a single-error outcome's error half): naming it hides
    // nothing, and once the operation gains an error the input becomes an Errors<...> union that the arm no longer
    // covers, so CS8509 names the new case. That keeps `error switch { TodoErrors.NotFound e => e }` legal.
    private static bool CoversInput(ITypeSymbol? matched, ITypeSymbol? input, INamedTypeSymbol error) =>
        matched is null
        || matched.SpecialType == SpecialType.System_Object
        || (SymbolEqualityComparer.Default.Equals(matched, Unwrap(input)) && !IsSpecificError(matched, error))
        || SymbolEqualityComparer.Default.Equals(matched, error)
        || ErrorTypes.IsOutcomeInterface(matched);

    private static bool IsSpecificError(ITypeSymbol type, INamedTypeSymbol error) =>
        type.IsSealed && ErrorTypes.InheritsFrom(type, error);

    private static ITypeSymbol? MatchedType(IPatternOperation pattern) =>
        pattern switch
        {
            ITypePatternOperation type => type.MatchedType,
            IDeclarationPatternOperation declaration => declaration.MatchedType,
            IRecursivePatternOperation recursive => recursive.MatchedType,
            _ => null,
        };
}
