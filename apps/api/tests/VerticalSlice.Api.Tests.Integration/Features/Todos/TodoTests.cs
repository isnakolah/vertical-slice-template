using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Tests.Integration.Features.Todos;

/// <summary>The Todo entity's rules.</summary>
public class TodoTests
{
    private static readonly DateTime FirstCompletion = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime SecondCompletion = FirstCompletion.AddHours(1);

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
}
