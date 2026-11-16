using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

[Authorize]
[CreateCommand(
    route: Routes.Users.Activate,
    summary: "Activate a user account",
    description: "Accepts a user ID as a route parameter, finds and activates the corresponding user in the database, and returns an OK result."
)]
public sealed record UserActivateCommand(
        [FromRoute] ApplicationUserID Id
    ) : IHttpRequest;

public sealed class UserActivateCommandHandler(
        IApplicationDbContext dbContext
    ) : IHttpRequestHandler<UserActivateCommand>
{
    public async Task<IResult> Handle(UserActivateCommand request, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstAsync(user => user.ID == request.Id, cancellationToken);

        user.Activate();

        await dbContext.SaveChangesAsync(cancellationToken);
        
        return ApiResult.Ok();
    }
}

public sealed class UserActivateCommandValidator : AbstractValidator<UserActivateCommand>
{
    public UserActivateCommandValidator(IApplicationDbContext dbContext)
    {
        RuleFor(command => command.Id)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("UserId cannot be empty")
            .MustAsync(async (id, cancellationToken) =>
            {
                return await dbContext.GetQueryable<ApplicationUser>()
                    .AnyAsync(user => user.ID == id, cancellationToken);
            }).WithMessage("UserId must be a valid user");
    }
}
