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
        [FromRoute] ApplicationUserId Id
    ) : IHttpRequest, IValidatable
{
    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

public sealed class UserActivateCommandHandler(
        IApplicationDbContext dbContext
    ) : IHttpRequestHandler<UserActivateCommand>
{
    public async Task<IResult> Handle(UserActivateCommand request, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrDefaultAsync(user => user.Id == request.Id, cancellationToken);

        if (user is null)
        {
            return ApiResult.NotFound<object>("User not found.");
        }

        user.Activate();

        await dbContext.SaveChangesAsync(cancellationToken);
        
        return ApiResult.Ok();
    }
}
