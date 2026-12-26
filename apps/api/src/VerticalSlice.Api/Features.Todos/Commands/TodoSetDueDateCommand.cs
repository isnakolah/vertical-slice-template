using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Todos.Commands;

using TodoSetDueDateOutcome = Outcome<
    TodoViewModel,
    TodoErrors.NotFound,
    RequestErrors.PreconditionFailed,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Set or clear a todo's due date</summary>
/// <remarks>
/// Sets the day a todo in one of the current user's organizations is due and returns the todo.
/// "<see cref="TodoDueDateDTO.DueDate"/>": null clears it. Past dates are accepted. Setting the date it already has
/// succeeds and changes nothing. Send its ETag in <paramref name="IfMatch"/> to update only the version you read.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.Todos.SetDueDate, FeatureKind.Operational)]
[UpdateCommand(Routes.Todos.DueDate)]
public sealed record TodoSetDueDateCommand(
        [FromRoute] TodoId Id,
        [FromBody] TodoDueDateDTO Todo,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : IValidatable, IHasRequestPromises<TodoSetDueDateCommand>
{
    public static void Promises(RequestPromises<TodoSetDueDateCommand> it) => it
        .IsAbout<Todo>()
            .SeenBy(Audience.ItsMembers)
            .OthersGet<TodoErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers)
        .Does((todo, request, caller) => todo.SetDueDate(request.Todo.DueDate))
            .SentAgain().ChangesNothing();

    public void Validate(Rules rules)
    {
        rules.For(Id).NotEmpty();
    }
}

public sealed class TodoSetDueDateCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<TodoSetDueDateCommand, TodoSetDueDateOutcome>
{
    public async Task<TodoSetDueDateOutcome> HandleAsync(TodoSetDueDateCommand request, CancellationToken cancellationToken)
    {
        (Todo todo, TodoErrors.NotFound? error) = await dbContext
            .GetQueryable<Todo>()
            .FirstOrErrorAsync(existing => existing.Id == request.Id, () => new TodoErrors.NotFound(request.Id), cancellationToken);

        if (error is TodoErrors.NotFound)
            return error;

        RequestErrors.PreconditionFailed? stale = ETag.Check(request.IfMatch, todo.Version);

        if (stale is RequestErrors.PreconditionFailed)
            return stale;

        todo.SetDueDate(request.Todo.DueDate);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<TodoSetDueDateOutcome>();

        return todo.ToTodoViewModel();
    }
}
