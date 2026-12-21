//using Microsoft.AspNetCore.Mvc;
//using VerticalSlice.Api.Features.Todos.Entities;
//using VerticalSlice.Api.Features.Todos.ViewModels;
//
//namespace VerticalSlice.Api.Features.Todos.Commands;
//
//using TodoSetDueDateOutcome  = Outcome<
//    TodoViewModel,
//    TodoErrors.NotFound,
//    PersistenceErrors.Duplicate,
//    PersistenceErrors.ReferenceMissing,
//    PersistenceErrors.Changed,
//    PersistenceErrors.SaveFailed>;
//
//[Authorize]
//[ActionCommand(Routes.Todos.DueDate)]
//public record TodoSetDueDateCommand(
//        [FromRoute] TodoId Id
//    ) : IHasRequestPromises<TodoCompleteCommand>
//{
//    public static void Promises(RequestPromises<TodoCompleteCommand> it)
//    {
//        throw new NotImplementedException();
//    }
//}
//
//public sealed class TodoCompleteCommandHandler(
//        IApplicationDbContext dbContext,
//        IDateTimeService dateTime
//    ) : IRequestHandler<TodoCompleteCommand, TodoSetDueDateOutcome>
//{
//    public async Task<TodoSetDueDateOutcome> HandleAsync(TodoSetDueDateCommand request, CancellationToken cancellationToken)
//    {
//        (Todo todo, )
//    }
//}
