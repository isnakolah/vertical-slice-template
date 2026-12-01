using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Users.ActivatePermission,
    summary: "Activate an existing permission",
    description: "Activates the permission with the specified ID."
)]
public sealed record PermissionActivateCommand(
        [FromRoute] PermissionId Id
    ) : IHttpRequest;
    
public sealed class PermissionActivateCommandHandler(
        IApplicationDbContext dbContext
    ) : IHttpRequestHandler<PermissionActivateCommand>
{
    public async Task<IResult> HandleAsync(PermissionActivateCommand request, CancellationToken cancellationToken)
    {
        var permission = await dbContext
            .GetQueryable<Permission>()
            .FirstOrDefaultAsync(permission => permission.Id == request.Id, cancellationToken);

        if (permission is null) return TypedResults.NotFound();

        permission.Activate();

        dbContext.Update(permission);

        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok();
    }
}

