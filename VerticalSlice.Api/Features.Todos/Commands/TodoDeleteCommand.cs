using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Todos.Commands;

[Authorize]
[DeleteCommand(
    route: Routes.Todos.Delete,
    summary: "Delete a todo",
    description: "Soft-deletes a todo in one of the current user's organizations."
)]
public sealed record TodoDeleteCommand(
        [FromRoute] TodoId Id
    ) : IHttpRequest;

public sealed class TodoDeleteCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser
    ) : IHttpRequestHandler<TodoDeleteCommand>
{
    public async Task<IResult> Handle(TodoDeleteCommand request, CancellationToken cancellationToken)
    {
        var todo = await dbContext
            .VisibleTodos(currentUser)
            .FirstOrDefaultAsync(todo => todo.Id == request.Id, cancellationToken);

        if (todo is null)
            return ApiResult.NotFound();

        dbContext.Delete(todo);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.Ok();
    }
}
