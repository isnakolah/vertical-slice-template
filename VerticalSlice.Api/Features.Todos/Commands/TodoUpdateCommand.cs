using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Todos.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Todos.Update,
    summary: "Update a todo",
    description: "Replaces the title and notes of a todo in one of the current user's organizations."
)]
public sealed record TodoUpdateCommand(
        [FromRoute] TodoId Id,
        [FromBody] TodoWriteDto Todo
    ) : IHttpRequest<TodoGetDto>;

public sealed class TodoUpdateCommandValidator : AbstractValidator<TodoUpdateCommand>
{
    public TodoUpdateCommandValidator()
    {
        RuleFor(command => command.Id).NotEmpty();

        RuleFor(command => command.Todo)
            .NotNull()
            .SetValidator(new TodoWriteDtoValidator());
    }
}

public sealed class TodoUpdateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IMapper mapper
    ) : IHttpRequestHandler<TodoUpdateCommand, TodoGetDto>
{
    public async Task<ApiResponse<TodoGetDto>> Handle(TodoUpdateCommand request, CancellationToken cancellationToken)
    {
        var todo = await dbContext
            .GetQueryable<Todo>()
            .Where(todo => dbContext
                .GetQueryable<OrganizationUser>()
                .Any(member =>
                    member.OrganizationId == todo.OrganizationId
                    && member.UserId == currentUser.UserId
                    && member.Status == OrganizationUserStatus.Active
                    && !member.IsDeleted))
            .FirstOrDefaultAsync(todo => todo.Id == request.Id, cancellationToken);

        if (todo is null)
            return ApiResult.NotFound<TodoGetDto>("Todo not found");

        todo.Update(request.Todo.Title, request.Todo.Notes);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.Ok(mapper.Map<TodoGetDto>(todo));
    }
}
