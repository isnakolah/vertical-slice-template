using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.Todos;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Tests.Integration.Errors;

public class OutcomeTests
{
    private static readonly TodoErrors.NotFound NotFound = new(default(TodoId));
    private static readonly TodoErrors.AlreadyCompleted AlreadyCompleted = new(default(TodoId), new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

    [Fact(DisplayName = "Outcome: a success deconstructs to the value and no error")]
    public void Success_Deconstructs()
    {
        Outcome<string, TodoErrors.NotFound, TodoErrors.AlreadyCompleted> outcome = "done";

        (string value, Errors<TodoErrors.NotFound, TodoErrors.AlreadyCompleted>? error) = outcome;

        error.Should().BeNull();
        value.Should().Be("done");
    }

    [Fact(DisplayName = "Outcome: each error deconstructs to that error")]
    public void EachError_Deconstructs()
    {
        Outcome<string, TodoErrors.NotFound, TodoErrors.AlreadyCompleted> notFound = NotFound;
        Outcome<string, TodoErrors.NotFound, TodoErrors.AlreadyCompleted> conflict = AlreadyCompleted;

        (string _, Errors<TodoErrors.NotFound, TodoErrors.AlreadyCompleted>? first) = notFound;
        (string _, Errors<TodoErrors.NotFound, TodoErrors.AlreadyCompleted>? second) = conflict;

        first!.Value.Value.Should().Be(NotFound);
        second!.Value.Value.Should().Be(AlreadyCompleted);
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
        IOutcome<string> success = (Outcome<string, TodoErrors.NotFound, TodoErrors.AlreadyCompleted>)"done";
        IOutcome<string> failure = (Outcome<string, TodoErrors.NotFound, TodoErrors.AlreadyCompleted>)AlreadyCompleted;

        success.Match(value => value, error => error.Code).Should().Be("done");
        failure.Match(value => value, error => error.Code).Should().Be("todo.already_completed");
        success.Failure().Should().BeNull();
        failure.Failure().Should().Be(AlreadyCompleted);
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
        OutcomeHttpExtensions.StatusCodeOf(typeof(TodoErrors.AlreadyCompleted)).Should().Be(409);

        FluentActions.Invoking(() => OutcomeHttpExtensions.StatusCodeOf(typeof(NotFoundError))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => OutcomeHttpExtensions.StatusCodeOf(typeof(string))).Should().Throw<ArgumentException>();
    }

    [Fact(DisplayName = "Outcome: an outcome's errors are grouped by the status they map to, with the 500 any request can send")]
    public void ErrorResponsesOf_GroupsByStatus()
    {
        IReadOnlyList<(int Status, Type[] Errors)> responses = OutcomeHttpExtensions.ErrorResponsesOf(typeof(Outcome<string, TodoErrors.AlreadyCompleted, TodoErrors.NotFound>));

        responses.Select(r => r.Status).Should().Equal(404, 409, 500);
        responses[0].Errors.Should().Equal(typeof(TodoErrors.NotFound));
        responses[1].Errors.Should().Equal(typeof(TodoErrors.AlreadyCompleted));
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
        ProblemDetails conflict = AlreadyCompleted.ToProblemDetails();

        notFound.Status.Should().Be(404);
        notFound.Title.Should().Be("Todo not found");
        notFound.Detail.Should().Be($"No todo with id '{NotFound.Id}' exists in your organization.");
        notFound.Extensions[OutcomeHttpExtensions.CodeExtension].Should().Be("todo.not_found");
        notFound.Extensions.Should().NotContainKey("success", because: "problem details carry no envelope fields");
        notFound.Should().NotBeOfType<HttpValidationProblemDetails>();

        conflict.Status.Should().Be(409);
        conflict.Extensions[OutcomeHttpExtensions.CodeExtension].Should().Be("todo.already_completed");
        // RFC 9457: a title doesn't change from one occurrence to the next, so neither does the message it's made from.
        conflict.Title.Should().Be("Todo already completed");
    }
}
