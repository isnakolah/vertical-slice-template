using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Commands;

using PermissionDeactivateOutcome = Outcome<
    Ok,
    AuthErrors.PermissionNotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed>;

[Authorize]
[UpdateCommand(
    route: Routes.Users.DeactivatePermission,
    summary: "Deactivate an existing permission",
    description: "Deactivates the permission with the specified ID."
)]
public sealed record PermissionDeactivateCommand(
        [FromRoute] PermissionId Id
    );

public sealed class PermissionDeactivateCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<PermissionDeactivateCommand, PermissionDeactivateOutcome>
{
    public async Task<PermissionDeactivateOutcome> HandleAsync(
        PermissionDeactivateCommand request, CancellationToken cancellationToken)
    {
        (Permission permission, AuthErrors.PermissionNotFound? error) = await dbContext
            .GetQueryable<Permission>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new AuthErrors.PermissionNotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is AuthErrors.PermissionNotFound)
            return error;

        permission.Deactivate();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Permissions have no concurrency token, so a change since the read means it was deleted.
                PersistenceErrors.Changed => new AuthErrors.PermissionNotFound(request.Id),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return TypedResults.Ok();
    }
}
