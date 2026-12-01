using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

[Authorize]
[DeleteCommand(
    route: Routes.Users.Delete,
    summary: "Delete a user account",
    description: "Accepts a user ID as a route parameter, deletes the corresponding user from the database, and returns an OK result."
)]
public sealed record UserDeleteCommand(
        [FromRoute] ApplicationUserId Id
    ) : IHttpRequest;

public sealed class UserDeleteCommandHandler(
        IApplicationDbContext dbContext
    ) : IHttpRequestHandler<UserDeleteCommand>
{
    public async Task<IResult> HandleAsync(UserDeleteCommand request, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrDefaultAsync(user => user.Id == request.Id, cancellationToken);

        if (user is null)
            throw new EntityNotFoundException(typeof(ApplicationUser), request.Id);

        user.Update(email: $"{user.Email}+deleted");

        dbContext.Delete(user);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.Ok();
    }
}
