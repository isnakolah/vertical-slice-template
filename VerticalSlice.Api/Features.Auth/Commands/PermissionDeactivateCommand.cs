using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Users.DeactivatePermission,
    summary: "Deactivate an existing permission",
    description: "Deactivates the permission with the specified ID."
)]
public sealed record PermissionDeactivateCommand(
        [FromRoute] PermissionId Id
    ) : IHttpRequest;
    
public sealed class PermissionDeactivateCommandHandler(
        IApplicationDbContext dbContext
    ) : IHttpRequestHandler<PermissionDeactivateCommand>
{
    public async Task<IResult> HandleAsync(PermissionDeactivateCommand request, CancellationToken cancellationToken)
    {
        var permission = await dbContext
            .GetQueryable<Permission>()
            .FirstOrDefaultAsync(permission => permission.Id == request.Id, cancellationToken);

        if (permission is null) return TypedResults.NotFound();

        permission.Deactivate();

        dbContext.Update(permission);

        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok();
    }
}

