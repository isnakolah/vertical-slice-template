using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Api.Tests.Integration.Errors;

/// <summary>The ET rules that close the gaps the compiler leaves (see <see cref="ExhaustivenessTests"/>).</summary>
public class ErrorHandlingAnalyzerTests
{
    private const string Outcome = "Outcome<string, TodoErrors.NotFound, PersistenceErrors.Changed>";
    private const string Errors = "Errors<TodoErrors.NotFound, PersistenceErrors.Changed>";

    [Fact(DisplayName = "ET rules: a handler-shaped method that handles every error is clean")]
    public async Task CleanCode_HasNoFindings()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze($$"""
            static class C
            {
                static string Read({{Outcome}} outcome)
                {
                    var (value, error) = outcome;

                    if (error is not null)
                        return error switch { TodoErrors.NotFound e => e.Code, PersistenceErrors.Changed e => e.Code };

                    return value;
                }

                static int Status(Error error) => error switch { ValidationError => 400, UnauthorizedError => 401, ForbiddenError => 403, NotFoundError => 404, ConflictError => 409, PreconditionFailedError => 412, UnsupportedMediaTypeError => 415, UnprocessableError => 422, TooManyRequestsError => 429, UnavailableError => 503, UnexpectedError => 500 };
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    // Twelve errors, the most an operation can declare (ErrorTypes.MaxErrors).
    private const string TwelveErrors =
        "TodoErrors.NotFound, PersistenceErrors.Changed, " +
        "VerticalSlice.Api.Features.UserManagement.UserErrors.NotFound, VerticalSlice.Api.Features.UserManagement.UserErrors.DetailsTaken, " +
        "VerticalSlice.Api.Features.Organizations.OrganizationErrors.NotFound, VerticalSlice.Api.Features.Organizations.OrganizationErrors.RoleNotFound, " +
        "VerticalSlice.Api.Features.FeatureManagement.FeatureErrors.NotFound, VerticalSlice.Api.Features.FeatureManagement.FeatureErrors.Disabled, " +
        "RequestErrors.Invalid, RequestErrors.Malformed, RequestErrors.Forbidden, RequestErrors.Unauthenticated";

    [Fact(DisplayName = "ET rules: an operation declaring the most errors allowed, twelve, is handled cleanly and exhaustively")]
    public async Task TwelveErrors_AreHandledCleanly()
    {
        string arms = string.Join(", ", TwelveErrors.Split(", ").Select(type => $"{type} e => e.Code"));

        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze($$"""
            static class C
            {
                static string Read(Outcome<string, {{TwelveErrors}}> outcome)
                {
                    var (value, error) = outcome;

                    if (error is not null)
                        return error switch { {{arms}} };

                    return value;
                }
            }
            """);

        diagnostics.Should().BeEmpty();

        string missingOne = string.Join(", ", TwelveErrors.Split(", ").Skip(1).Select(type => $"{type} e => e.Code"));
        ConsumerCompilation.Compile($$"""
            static class C
            {
                static string Code(Errors<{{TwelveErrors}}> error) => error switch { {{missingOne}} };
            }
            """).Select(d => d.Id).Should().Contain("CS8509", because: "the switch over twelve errors is still checked for exhaustiveness");
    }

    [Theory(DisplayName = "ET0001: a catch-all arm in a switch over errors is an error")]
    [InlineData("_")]
    [InlineData("var other")]
    [InlineData("Error")]
    [InlineData("{ }")]
    public async Task CatchAllArm_IsET0001(string arm)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze($$"""
            static class C
            {
                static int Status({{Errors}} error) => error switch
                {
                    TodoErrors.NotFound => 404,
                    {{arm}} => 0,
                };
            }
            """);

        diagnostics.Select(d => d.Id).Should().Equal("ET0001");
        diagnostics[0].Severity.Should().Be(DiagnosticSeverity.Error);
    }

    [Fact(DisplayName = "ET0001: a guarded arm isn't a catch-all")]
    public async Task GuardedArm_IsNotACatchAll()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze($$"""
            static class C
            {
                static int Status({{Errors}} error) => error switch
                {
                    TodoErrors.NotFound n when n.Code.Length > 100 => 1,
                    TodoErrors.NotFound => 404,
                    PersistenceErrors.Changed => 409,
                };
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0001: naming the one error of a single-error outcome isn't a catch-all")]
    public async Task SingleErrorArm_IsNotACatchAll()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze("""
            static class C
            {
                static Outcome<string, TodoErrors.NotFound, PersistenceErrors.Changed> Pass(Outcome<int, PersistenceErrors.Changed> outcome)
                {
                    var (value, error) = outcome;

                    if (error != null)
                        return error switch
                        {
                            PersistenceErrors.Changed changed => changed,
                        };

                    return value.ToString();
                }
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0001: a discard over a single error is still a catch-all")]
    public async Task DiscardOverSingleError_IsET0001()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze("""
            static class C
            {
                static string Code(PersistenceErrors.Changed error) => error switch { _ => error.Code };
            }
            """);

        diagnostics.Select(d => d.Id).Should().Equal("ET0001");
    }

    [Fact(DisplayName = "ET0002: a switch statement over errors is an error")]
    public async Task SwitchStatement_IsET0002()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze($$"""
            static class C
            {
                static int Status({{Errors}} error)
                {
                    switch (error)
                    {
                        case TodoErrors.NotFound: return 404;
                        case PersistenceErrors.Changed: return 409;
                    }

                    return 0;
                }
            }
            """);

        diagnostics.Select(d => d.Id).Should().Equal("ET0002");
    }

    [Fact(DisplayName = "ET0003: matching a whole error kind in an operation's switch is an error")]
    public async Task KindArm_IsET0003()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze($$"""
            static class C
            {
                static int Status({{Errors}} error) => error switch
                {
                    NotFoundError => 404,
                    PersistenceErrors.Changed => 409,
                };
            }
            """);

        diagnostics.Select(d => d.Id).Should().Equal("ET0003");
    }

    [Fact(DisplayName = "ET0004: an error outside a static XxxErrors class is a warning")]
    public async Task LooseError_IsET0004()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeStandalone("""
            namespace VerticalSlice.Kernel
            {
                public closed record Error(string Code);
                public closed record NotFoundError(string Code) : Error(Code);

                public sealed record Loose() : NotFoundError("loose");

                public static class WidgetErrors
                {
                    public sealed record NotFound() : NotFoundError("widget.not_found");
                }
            }
            """);

        await Verify(ConsumerCompilation.Describe(diagnostics));
    }

    [Theory(DisplayName = "ET0006: deconstructions that are checked straight away are accepted")]
    [InlineData("var (value, error) = outcome; if (error is not null) return error.ToString()!; return value;")]
    [InlineData("var (value, error) = outcome; if (error != null) throw new InvalidOperationException(); return value;")]
    [InlineData("var (value, error) = outcome; if (null != error) { return \"failed\"; } return value;")]
    [InlineData("var (value, error) = outcome; if ((error is { })) return \"failed\"; return value;")]
    [InlineData("var (_, error) = outcome; return error is null ? \"ok\" : \"failed\";")]
    public async Task CheckedDeconstruction_IsAccepted(string body)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze(Method(body));

        diagnostics.Should().BeEmpty();
    }

    [Theory(DisplayName = "ET0006: deconstructions that can read a default value are errors")]
    [InlineData("var (value, _) = outcome; return value;", "discarded")]
    [InlineData("var (value, error) = outcome; return value;", "right after")]
    [InlineData("var (value, error) = outcome; var copy = value; if (error is not null) return \"failed\"; return copy;", "right after")]
    [InlineData("var (value, error) = outcome; if (error is not null) Console.WriteLine(error); return value;", "must leave")]
    [InlineData("var (value, error) = outcome; if (error is null) return value; return \"failed\";", "right after")]
    public async Task UncheckedDeconstruction_IsET0006(string body, string reason)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze(Method(body));

        diagnostics.Select(d => d.Id).Should().Equal("ET0006");
        diagnostics[0].GetMessage().Should().Contain(reason);
    }

    [Theory(DisplayName = "ET0006: a type check that names a step's only error counts as the check")]
    [InlineData("var (value, error) = outcome; if (error is TodoErrors.NotFound notFound) return notFound.Code; return value;")]
    [InlineData("var (value, error) = outcome; if (error is TodoErrors.NotFound) return \"missing\"; return value;")]
    [InlineData("var (value, error) = outcome; if (error is NotFoundError notFound) return notFound.Code; return value;")]
    public async Task TypeCheckOfTheOnlyError_IsAccepted(string body)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze(SingleErrorMethod(body));

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0006: a type check that names one of several errors lets the others through")]
    public async Task TypeCheckOfOneOfSeveralErrors_IsET0006()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze(
            Method("var (value, error) = outcome; if (error is TodoErrors.NotFound notFound) return notFound.Code; return value;"));

        await Verify(ConsumerCompilation.Describe(diagnostics));
    }

    [Fact(DisplayName = "ET0006: a type check that doesn't leave is an error")]
    public async Task TypeCheckThatDoesNotLeave_IsET0006()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze(SingleErrorMethod(
            "var (value, error) = outcome; if (error is TodoErrors.NotFound notFound) Console.WriteLine(notFound); return value;"));

        await Verify(ConsumerCompilation.Describe(diagnostics));
    }

    [Theory(DisplayName = "ET0015: passing errors on to an outcome that covers each one is accepted")]
    [InlineData("Outcome<int, TodoErrors.NotFound, PersistenceErrors.Changed>")]
    [InlineData("Outcome<int, PersistenceErrors.Changed, RequestErrors.Invalid, TodoErrors.NotFound>")] // Order and extras don't matter.
    [InlineData("Outcome<int, NotFoundError, ConflictError>")] // A kind takes every error of that kind, as TryFromError does.
    [InlineData("Outcome<int, PersistenceErrors.Changed, NotFoundError>")]
    public async Task PassOnToCoveringOutcome_IsAccepted(string target)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze(PassOnMethod(target));

        diagnostics.Should().BeEmpty();
    }

    [Theory(DisplayName = "ET0015: passing errors on to an outcome that leaves one out is an error naming it")]
    [InlineData("Outcome<int, TodoErrors.NotFound, RequestErrors.Invalid>", "Changed")]
    [InlineData("Outcome<int, RequestErrors.Invalid, NotFoundError>", "Changed")]
    [InlineData("Outcome<int, RequestErrors.Invalid, RequestErrors.Malformed>", "NotFound")]
    public async Task PassOnToOutcomeMissingAnError_IsET0015(string target, string missing)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze(PassOnMethod(target));

        diagnostics.Select(d => d.Id).Should().Contain("ET0015").And.OnlyContain(id => id == "ET0015");
        diagnostics.Select(d => d.GetMessage()).Should().Contain(message => message.Contains(missing));
    }

    [Theory(DisplayName = "ET0015: a save-shaped Errors<...>? unwrapped by a pattern is checked the same way")]
    [InlineData("Outcome<int, TodoErrors.NotFound, PersistenceErrors.Changed, RequestErrors.Invalid>", null)]
    [InlineData("Outcome<int, TodoErrors.NotFound, RequestErrors.Invalid>", "Changed")]
    public async Task NullablePassOn_IsCheckedToo(string target, string? missing)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze($$"""
            static class C
            {
                static {{target}} Pass({{Errors}}? errors)
                {
                    if (errors is { } failed)
                        return failed.PassOn<{{target}}>();

                    return 1;
                }
            }
            """);

        if (missing is null)
            diagnostics.Should().BeEmpty();
        else
            diagnostics.Should().ContainSingle().Which.GetMessage().Should().Contain(missing);
    }

    [Theory(DisplayName = "ET0015: after Replace, the outcome must list the errors left and every answer")]
    [InlineData(".Replace((PersistenceErrors.Changed changed) => new TodoErrors.NotFound(default))", "Outcome<int, TodoErrors.NotFound>", null)]
    [InlineData(".Replace((ConflictError conflict) => new TodoErrors.NotFound(default))", "Outcome<int, TodoErrors.NotFound>", null)] // A kind replaces every error of that kind.
    [InlineData(".Replace((PersistenceErrors.Changed changed) => 0)", "Outcome<int, TodoErrors.NotFound>", null)] // A success answer.
    [InlineData(".Replace((PersistenceErrors.Changed changed) => new RequestErrors.PreconditionFailed()).Replace((TodoErrors.NotFound notFound) => 0)", "Outcome<int, RequestErrors.PreconditionFailed>", null)]
    [InlineData(".Replace((TodoErrors.NotFound notFound) => 0)", "Outcome<int, TodoErrors.NotFound>", "Changed")] // An error left over.
    [InlineData(".Replace((PersistenceErrors.Changed changed) => new RequestErrors.PreconditionFailed())", "Outcome<int, TodoErrors.NotFound>", "PreconditionFailed")] // An answer not listed.
    [InlineData(".Replace((PersistenceErrors.Changed changed) => \"gone\")", "Outcome<int, TodoErrors.NotFound>", "string")] // A success of another type.
    public async Task PassOnAfterReplace_IsChecked(string replacements, string target, string? missing)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze($$"""
            static class C
            {
                static {{target}} Pass({{Errors}} errors) => errors{{replacements}}.PassOn<{{target}}>();
            }
            """);

        if (missing is null)
            diagnostics.Should().BeEmpty();
        else
            diagnostics.Should().ContainSingle().Which.GetMessage().Should().Contain(missing);
    }

    [Fact(DisplayName = "ET0015: replacements kept in a variable can't be checked, so PassOn on them is an error")]
    public async Task PassOnReplacementsFromAVariable_IsET0015()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.Analyze($$"""
            static class C
            {
                static Outcome<int, TodoErrors.NotFound> Pass({{Errors}} errors)
                {
                    ErrorReplacements replaced = errors.Replace((PersistenceErrors.Changed changed) => new TodoErrors.NotFound(default));
                    return replaced.PassOn<Outcome<int, TodoErrors.NotFound>>();
                }
            }
            """);

        diagnostics.Should().ContainSingle().Which.GetMessage().Should().Contain("one expression");
    }

    private static string PassOnMethod(string target) => $$"""
        static class C
        {
            static {{target}} Pass({{Errors}} errors) => errors.PassOn<{{target}}>();
        }
        """;

    private static string SingleErrorMethod(string body) => $$"""
        static class C
        {
            static string Read(Outcome<string, TodoErrors.NotFound> outcome)
            {
                {{body}}
            }
        }
        """;

    private static string Method(string body) => $$"""
        static class C
        {
            static string Read({{Outcome}} outcome)
            {
                {{body}}
            }
        }
        """;
}
