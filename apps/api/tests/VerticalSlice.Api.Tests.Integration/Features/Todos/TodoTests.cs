using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Tests.Integration.Features.Todos;

/// <summary>The Todo entity's rules.</summary>
public class TodoTests
{
    private static readonly DateTime FirstCompletion = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime SecondCompletion = FirstCompletion.AddHours(1);
    private static readonly DateOnly Christmas = new(2026, 12, 25);

    [Fact(DisplayName = "Todo: completing an open todo records when")]
    public void Complete_OpenTodo_RecordsWhen()
    {
        Todo todo = Todo.Create(default(OrganizationId), "Write tests", notes: null);

        todo.Complete(FirstCompletion);

        todo.IsCompleted.Should().BeTrue();
        todo.CompletedOn.Should().Be(FirstCompletion);
    }

    [Fact(DisplayName = "Todo: completing a completed todo changes nothing, keeping the first completion time")]
    public void Complete_CompletedTodo_ChangesNothing()
    {
        Todo todo = Todo.Create(default(OrganizationId), "Write tests", notes: null);
        todo.Complete(FirstCompletion);

        todo.Complete(SecondCompletion);

        todo.IsCompleted.Should().BeTrue();
        todo.CompletedOn.Should().Be(FirstCompletion, because: "a repeated completion must not move it");
    }

    [Theory(DisplayName = "Todo: snoozing an open todo makes it due tomorrow, unless it's already due after today")]
    [InlineData(null, "2026-12-26")]
    [InlineData("2026-12-20", "2026-12-26")]
    [InlineData("2026-12-25", "2026-12-26")]
    [InlineData("2026-12-26", "2026-12-26")]
    [InlineData("2026-12-31", "2026-12-31")]
    public void Snooze_OpenTodo_IsDueTomorrowOrLater(string? dueDate, string expected)
    {
        Todo todo = Todo.Create(default(OrganizationId), "Wash the dishes", notes: null);
        todo.SetDueDate(dueDate is null ? null : DateOnly.Parse(dueDate));

        todo.Snooze(Christmas);

        todo.DueDate.Should().Be(DateOnly.Parse(expected));
    }

    [Theory(DisplayName = "Todo: snoozing a completed todo changes nothing")]
    [InlineData(null)]
    [InlineData("2026-12-20")]
    public void Snooze_CompletedTodo_ChangesNothing(string? dueDate)
    {
        DateOnly? before = dueDate is null ? null : DateOnly.Parse(dueDate);
        Todo todo = Todo.Create(default(OrganizationId), "Wash the dishes", notes: null);
        todo.SetDueDate(before);
        todo.Complete(FirstCompletion);

        todo.Snooze(Christmas);

        todo.DueDate.Should().Be(before);
    }
}
