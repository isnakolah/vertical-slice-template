using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Todos;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Tests.Integration.Features.Todos;

/// <summary>The Todo entity's rules, each returning its specific error as a value.</summary>
public class TodoTests
{
    private static readonly DateTime FirstCompletion = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime SecondCompletion = FirstCompletion.AddHours(1);

    [Fact(DisplayName = "Todo: completing an open todo succeeds and records when")]
    public void Complete_OpenTodo_Succeeds()
    {
        Todo todo = Todo.Create(default(OrganizationId), "Write tests", notes: null);

        (Todo completed, TodoErrors.AlreadyCompleted? error) = todo.Complete(FirstCompletion);

        error.Should().BeNull();
        completed.Should().BeSameAs(todo);
        todo.IsCompleted.Should().BeTrue();
        todo.CompletedOn.Should().Be(FirstCompletion);
    }

    [Fact(DisplayName = "Todo: completing a completed todo returns AlreadyCompleted and keeps the first completion time")]
    public void Complete_CompletedTodo_ReturnsAlreadyCompleted()
    {
        Todo todo = Todo.Create(default(OrganizationId), "Write tests", notes: null);
        todo.Complete(FirstCompletion);

        (Todo _, TodoErrors.AlreadyCompleted? error) = todo.Complete(SecondCompletion);

        error.Should().BeOfType<TodoErrors.AlreadyCompleted>()
            .Which.CompletedOn.Should().Be(FirstCompletion);
        error!.Code.Should().Be("todo.already_completed");
        todo.CompletedOn.Should().Be(FirstCompletion, because: "a refused completion changes nothing");
    }
}
