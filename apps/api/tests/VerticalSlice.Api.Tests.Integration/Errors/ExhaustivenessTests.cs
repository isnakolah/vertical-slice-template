using System.Collections.Immutable;

namespace VerticalSlice.Api.Tests.Integration.Errors;

/// <summary>
/// What the compiler itself guarantees about the kernel's errors, checked by compiling consumer snippets against the
/// app. These are the reasons the model needs no discard arms, and why ET0002 exists.
/// </summary>
public class ExhaustivenessTests
{
    private const string Outcome = "Outcome<string, TodoErrors.NotFound, TodoErrors.AlreadyCompleted>";
    private const string Errors = "Errors<TodoErrors.NotFound, TodoErrors.AlreadyCompleted>";

    [Fact(DisplayName = "Errors: a switch naming every error kind needs no discard")]
    public void EveryKind_IsExhaustive()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> diagnostics = ConsumerCompilation.Compile("""
            static class C
            {
                static int Status(Error error) => error switch
                {
                    ValidationError => 400,
                    UnauthorizedError => 401,
                    ForbiddenError => 403,
                    NotFoundError => 404,
                    ConflictError => 409,
                    PreconditionFailedError => 412,
                    UnsupportedMediaTypeError => 415,
                    UnprocessableError => 422,
                    TooManyRequestsError => 429,
                    UnavailableError => 503,
                    UnexpectedError => 500,
                };
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "Errors: a switch missing an error kind gives CS8509")]
    public void MissingKind_GivesCS8509()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> diagnostics = ConsumerCompilation.Compile("""
            static class C
            {
                static int Status(Error error) => error switch
                {
                    ValidationError => 400,
                    UnauthorizedError => 401,
                    ForbiddenError => 403,
                    NotFoundError => 404,
                };
            }
            """);

        diagnostics.Select(d => d.Id).Should().Equal("CS8509");
    }

    [Fact(DisplayName = "Errors: a switch naming every error of an operation needs no discard")]
    public void EveryOperationError_IsExhaustive()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> diagnostics = ConsumerCompilation.Compile($$"""
            static class C
            {
                static string Code({{Errors}} error) => error switch
                {
                    TodoErrors.NotFound e => e.Code,
                    TodoErrors.AlreadyCompleted e => e.Code,
                };
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "Errors: a switch missing an operation's error gives CS8509 naming it")]
    public void MissingOperationError_GivesCS8509NamingIt()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> diagnostics = ConsumerCompilation.Compile($$"""
            static class C
            {
                static string Code({{Errors}} error) => error switch
                {
                    TodoErrors.NotFound e => e.Code,
                };
            }
            """);

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("CS8509");
        diagnostics[0].GetMessage().Should().Contain("AlreadyCompleted");
    }

    [Fact(DisplayName = "Errors: when a single-error operation gains an error, the switch naming its error gives CS8509")]
    public void SingleErrorSwitch_BreaksWhenAnErrorIsAdded()
    {
        const string Handler = """
            static class C
            {
                static Outcome<string, TodoErrors.NotFound, TodoErrors.AlreadyCompleted> Pass(Outcome<int, {0}> outcome)
                {
                    var (value, error) = outcome;

                    if (error != null)
                        return error switch
                        {
                            TodoErrors.AlreadyCompleted alreadyCompleted => alreadyCompleted,
                        };

                    return value.ToString();
                }
            }
            """;

        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> single = ConsumerCompilation.Compile(Handler.Replace("{0}", "TodoErrors.AlreadyCompleted"));
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> grown = ConsumerCompilation.Compile(Handler.Replace("{0}", "TodoErrors.AlreadyCompleted, TodoErrors.NotFound"));

        single.Should().BeEmpty();
        grown.Should().ContainSingle().Which.Id.Should().Be("CS8509");
        grown[0].GetMessage().Should().Contain("NotFound");
    }

    [Fact(DisplayName = "Errors: deconstructing then checking the error needs no '!' and has no nullable warnings")]
    public void Deconstruction_NeedsNoSuppression()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> diagnostics = ConsumerCompilation.Compile($$"""
            static class C
            {
                static string Read({{Outcome}} outcome)
                {
                    var (value, error) = outcome;

                    if (error is not null)
                        return error switch { TodoErrors.NotFound e => e.Code, TodoErrors.AlreadyCompleted e => e.Code };

                    return value.ToUpperInvariant();
                }
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "Errors: TryGetValue gives flow analysis on both sides and stays exhaustive")]
    public void TryGetValue_FlowsNullabilityBothWays()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> clean = ConsumerCompilation.Compile($$"""
            static class C
            {
                static string Read({{Outcome}} outcome) =>
                    outcome.TryGetValue(out var value, out var error)
                        ? value.ToUpperInvariant()
                        : error switch { TodoErrors.NotFound e => e.Code, TodoErrors.AlreadyCompleted e => e.Code };
            }
            """);

        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> missing = ConsumerCompilation.Compile($$"""
            static class C
            {
                static string Read({{Outcome}} outcome) =>
                    outcome.TryGetValue(out var value, out var error)
                        ? value.ToUpperInvariant()
                        : error switch { TodoErrors.NotFound e => e.Code };
            }
            """);

        clean.Should().BeEmpty();
        missing.Select(d => d.Id).Should().Equal("CS8509");
    }

    [Fact(DisplayName = "Errors: switch statements aren't checked for exhaustiveness, which is why ET0002 bans them")]
    public void SwitchStatement_IsNotChecked()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> diagnostics = ConsumerCompilation.Compile($$"""
            static class C
            {
                static int Status({{Errors}} error)
                {
                    switch (error)
                    {
                        case TodoErrors.NotFound:
                            return 404;
                    }

                    return 0;
                }
            }
            """);

        diagnostics.Should().BeEmpty(because: "the compiler says nothing about the missing AlreadyCompleted case");
    }

    [Fact(DisplayName = "Errors: adding an error kind outside the kernel gives CS9382")]
    public void DerivingErrorOutsideTheKernel_GivesCS9382()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> diagnostics = ConsumerCompilation.Compile("""
            public abstract record TeapotError(string Code, string Message) : Error(Code, Message);
            """);

        diagnostics.Select(d => d.Id).Should().Contain("CS9382");
    }

    [Fact(DisplayName = "Errors: another assembly, such as a second app, can declare its own errors under a kind")]
    public void DerivingAKindOutsideTheKernel_IsAllowed()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> diagnostics = ConsumerCompilation.Compile("""
            public static class MineErrors
            {
                public sealed record NotFound() : NotFoundError("mine.not_found", "Not found.")
                {
                    public override string Detail => "No mine with that id.";
                }
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "Errors: instantiating an error kind gives CS0144")]
    public void InstantiatingAKind_GivesCS0144()
    {
        ImmutableArray<Microsoft.CodeAnalysis.Diagnostic> diagnostics = ConsumerCompilation.Compile("""
            static class C
            {
                static Error Make() => new NotFoundError("x", "y");
            }
            """);

        diagnostics.Select(d => d.Id).Should().Contain("CS0144");
    }
}
