using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.Todos;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Tests.Integration.Errors;

public class OutcomeTests
{
    private static readonly TodoErrors.NotFound NotFound = new(default(TodoId));
    private static readonly PersistenceErrors.Changed Changed = new();

    [Fact(DisplayName = "Outcome: a success deconstructs to the value and no error")]
    public void Success_Deconstructs()
    {
        Outcome<string, TodoErrors.NotFound, PersistenceErrors.Changed> outcome = "done";

        (string value, Errors<TodoErrors.NotFound, PersistenceErrors.Changed>? error) = outcome;

        error.Should().BeNull();
        value.Should().Be("done");
    }

    [Fact(DisplayName = "Outcome: each error deconstructs to that error")]
    public void EachError_Deconstructs()
    {
        Outcome<string, TodoErrors.NotFound, PersistenceErrors.Changed> notFound = NotFound;
        Outcome<string, TodoErrors.NotFound, PersistenceErrors.Changed> conflict = Changed;

        (string _, Errors<TodoErrors.NotFound, PersistenceErrors.Changed>? first) = notFound;
        (string _, Errors<TodoErrors.NotFound, PersistenceErrors.Changed>? second) = conflict;

        first!.Value.Value.Should().Be(NotFound);
        second!.Value.Value.Should().Be(Changed);
    }

    [Fact(DisplayName = "Errors: PassOn returns the error as an outcome that lists it among others")]
    public void PassOn_ReturnsTheErrorAsTheWiderOutcome()
    {
        Errors<TodoErrors.NotFound, PersistenceErrors.Changed> errors = Changed;

        Outcome<string, RequestErrors.Invalid, PersistenceErrors.Changed, TodoErrors.NotFound> outcome =
            errors.PassOn<Outcome<string, RequestErrors.Invalid, PersistenceErrors.Changed, TodoErrors.NotFound>>();

        outcome.Value.Should().Be(Changed);
    }

    [Fact(DisplayName = "Errors: PassOn to an outcome that doesn't list the error is unreachable, not a wrong answer")]
    public void PassOn_ToAnOutcomeMissingTheError_Throws()
    {
        Errors<TodoErrors.NotFound, PersistenceErrors.Changed> errors = Changed;

        // In an app, ET0015 stops this at build time; the analyzer doesn't run on this project, so the guard shows.
        Action act = () => errors.PassOn<Outcome<string, TodoErrors.NotFound>>();

        act.Should().Throw<System.Diagnostics.UnreachableException>().WithMessage("*Changed*ET0015*");
    }

    [Fact(DisplayName = "Errors: Replace answers the errors it names and PassOn passes the others on unchanged")]
    public void Replace_AnswersTheNamedErrorsOnly()
    {
        Errors<TodoErrors.NotFound, PersistenceErrors.Changed> changed = Changed;
        Errors<TodoErrors.NotFound, PersistenceErrors.Changed> notFound = NotFound;
        RequestErrors.PreconditionFailed replacement = new();

        Outcome<string, TodoErrors.NotFound, RequestErrors.PreconditionFailed> fromChanged = changed
            .Replace((PersistenceErrors.Changed error) => replacement)
            .PassOn<Outcome<string, TodoErrors.NotFound, RequestErrors.PreconditionFailed>>();
        Outcome<string, TodoErrors.NotFound, RequestErrors.PreconditionFailed> fromNotFound = notFound
            .Replace((PersistenceErrors.Changed error) => replacement)
            .PassOn<Outcome<string, TodoErrors.NotFound, RequestErrors.PreconditionFailed>>();

        fromChanged.Value.Should().Be(replacement);
        fromNotFound.Value.Should().Be(NotFound, because: "an error that isn't replaced is passed on unchanged");
    }

    [Fact(DisplayName = "Errors: Replace can answer with success, and the first replacement that matches wins")]
    public void Replace_CanSucceed_AndTheFirstMatchWins()
    {
        Errors<TodoErrors.NotFound, PersistenceErrors.Changed> errors = Changed;

        Outcome<string, RequestErrors.PreconditionFailed> outcome = errors
            .Replace((PersistenceErrors.Changed error) => "already gone")
            .Replace((ConflictError error) => new RequestErrors.PreconditionFailed())
            .Replace((TodoErrors.NotFound error) => "not there")
            .PassOn<Outcome<string, RequestErrors.PreconditionFailed>>();

        outcome.Value.Should().Be("already gone");
        errors.Error.Should().Be(Changed);
    }

    [Fact(DisplayName = "Outcome: with one error, the error half is that error type")]
    public void SingleError_DeconstructsToTheErrorItself()
    {
        Outcome<string, TodoErrors.NotFound> outcome = NotFound;

        (string _, TodoErrors.NotFound? error) = outcome;

        error.Should().BeSameAs(NotFound);
    }

    [Fact(DisplayName = "Outcome: default(Outcome) is neither a success nor an error, so reading it throws")]
    public void Default_Throws()
    {
        Outcome<string, TodoErrors.NotFound> outcome = default(Outcome<string, TodoErrors.NotFound>);

        outcome.Invoking(o => o.Deconstruct(out _, out _)).Should().Throw<InvalidOperationException>();
        outcome.Invoking(o => o.TryGetValue(out _, out _)).Should().Throw<InvalidOperationException>();
        outcome.Invoking(o => o.Failure()).Should().Throw<InvalidOperationException>();
    }

    [Fact(DisplayName = "Outcome: TryGetValue returns the value or the error")]
    public void TryGetValue_SplitsBothWays()
    {
        Outcome<string, TodoErrors.NotFound> success = "done";
        Outcome<string, TodoErrors.NotFound> failure = NotFound;

        success.TryGetValue(out string? value, out TodoErrors.NotFound? none).Should().BeTrue();
        failure.TryGetValue(out _, out TodoErrors.NotFound? error).Should().BeFalse();

        value.Should().Be("done");
        none.Should().BeNull();
        error.Should().BeSameAs(NotFound);
    }

    [Fact(DisplayName = "Outcome: Match and Failure see any arity through IOutcome")]
    public void MatchAndFailure_WorkThroughTheInterface()
    {
        IOutcome<string> success = (Outcome<string, TodoErrors.NotFound, PersistenceErrors.Changed>)"done";
        IOutcome<string> failure = (Outcome<string, TodoErrors.NotFound, PersistenceErrors.Changed>)Changed;

        success.Match(value => value, error => error.Code).Should().Be("done");
        failure.Match(value => value, error => error.Code).Should().Be("persistence.changed");
        success.Failure().Should().BeNull();
        failure.Failure().Should().Be(Changed);
    }

    [Fact(DisplayName = "Outcome: arities are generated for 1 to 12 errors")]
    public void Arities_GoUpToTwelve()
    {
        Assembly app = typeof(IOutcome).Assembly;

        app.GetType("VerticalSlice.Kernel.Outcome`2").Should().NotBeNull();
        app.GetType("VerticalSlice.Kernel.Outcome`13").Should().NotBeNull();
        app.GetType("VerticalSlice.Kernel.Outcome`14").Should().BeNull();
        app.GetType("VerticalSlice.Kernel.Errors`2").Should().NotBeNull();
        app.GetType("VerticalSlice.Kernel.Errors`12").Should().NotBeNull();
        app.GetType("VerticalSlice.Kernel.Errors`13").Should().BeNull();
    }

    [Fact(DisplayName = "Outcome: StatusCodeOf maps an error type without an instance")]
    public void StatusCodeOf_UsesTheKind()
    {
        OutcomeHttpExtensions.StatusCodeOf(typeof(TodoErrors.NotFound)).Should().Be(404);
        OutcomeHttpExtensions.StatusCodeOf(typeof(PersistenceErrors.Changed)).Should().Be(409);

        FluentActions.Invoking(() => OutcomeHttpExtensions.StatusCodeOf(typeof(NotFoundError))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => OutcomeHttpExtensions.StatusCodeOf(typeof(string))).Should().Throw<ArgumentException>();
    }

    [Fact(DisplayName = "Outcome: an outcome's errors are grouped by the status they map to, with the 500 any request can send")]
    public void ErrorResponsesOf_GroupsByStatus()
    {
        IReadOnlyList<(int Status, Type[] Errors)> responses = OutcomeHttpExtensions.ErrorResponsesOf(typeof(Outcome<string, PersistenceErrors.Changed, TodoErrors.NotFound>));

        responses.Select(r => r.Status).Should().Equal(404, 409, 500);
        responses[0].Errors.Should().Equal(typeof(TodoErrors.NotFound));
        responses[1].Errors.Should().Equal(typeof(PersistenceErrors.Changed));
        responses[2].Errors.Should().Equal(typeof(ServerErrors.Unexpected));
    }

    [Fact(DisplayName = "Outcome: an error type's code is read without an instance from the caller")]
    public void CodeOf_ReadsTheTypesCode()
    {
        OutcomeHttpExtensions.CodeOf(typeof(TodoErrors.NotFound)).Should().Be("todo.not_found");
        OutcomeHttpExtensions.CodeOf(typeof(PersistenceErrors.Duplicate)).Should().Be("persistence.duplicate");
        OutcomeHttpExtensions.CodeOf(typeof(ServerErrors.Unexpected)).Should().Be("server.error");
    }

    [Fact(DisplayName = "Problem details: each kind maps to its status and carries the error's code")]
    public void ProblemDetails_CarryStatusAndCode()
    {
        ProblemDetails notFound = NotFound.ToProblemDetails();
        ProblemDetails conflict = Changed.ToProblemDetails();

        notFound.Status.Should().Be(404);
        notFound.Title.Should().Be("Todo not found");
        notFound.Detail.Should().Be($"No todo with id '{NotFound.Id}' exists in your organization.");
        notFound.Extensions[OutcomeHttpExtensions.CodeExtension].Should().Be("todo.not_found");
        notFound.Extensions.Should().NotContainKey("success", because: "problem details carry no envelope fields");
        notFound.Should().NotBeOfType<HttpValidationProblemDetails>();

        conflict.Status.Should().Be(409);
        conflict.Extensions[OutcomeHttpExtensions.CodeExtension].Should().Be("persistence.changed");
        // RFC 9457: a title doesn't change from one occurrence to the next, so neither does the message it's made from.
        conflict.Title.Should().Be("The data was changed by someone else");
    }
}
