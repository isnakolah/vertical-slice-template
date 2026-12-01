using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.Todos.ViewModels;
namespace VerticalSlice.Api.Features.Todos.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Todos.Update,
    summary: "Update a todo",
    description: "Replaces the title and notes of a todo in one of the current user's organizations."
)]
public sealed record TodoUpdateCommand(
        [FromRoute] TodoId Id,
        [FromBody] TodoCreateDTO Todo
    ) : IHttpRequest<TodoViewModel>, IValidatable
{
    // The body's rules come from TodoCreateDTO.
    public void Validate(Rules rules)
    {
        rules.For(Id).NotEmpty();
    }
}

public sealed class TodoUpdateCommandHandler(
        IApplicationDbContext dbContext,
        IMapper mapper
    ) : IHttpRequestHandler<TodoUpdateCommand, TodoViewModel>
{
    public async Task<ApiResponse<TodoViewModel>> HandleAsync(TodoUpdateCommand request, CancellationToken cancellationToken)
    {
        var todo = await dbContext
            .GetQueryable<Todo>()
            .FirstOrDefaultAsync(todo => todo.Id == request.Id, cancellationToken);

        if (todo is null)
            return ApiResult.NotFound<TodoViewModel>("Todo not found");

        todo.Update(request.Todo.Title, request.Todo.Notes);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.Ok(mapper.Map<TodoViewModel>(todo));
    }
}
