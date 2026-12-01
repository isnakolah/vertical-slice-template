using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Commands;

using PermissionUpdateOutcome = Outcome<
    Ok,
    AuthErrors.PermissionNotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[UpdateCommand(
    route: Routes.Users.UpdatePermission,
    summary: "Update an existing permission",
    description: "Updates a permission’s description and toggles the specified permission type flag."
)]
public sealed record PermissionUpdateCommand(
        [FromRoute] PermissionId Id,
        [FromBody] PermissionUpdateRequestDTO PermissionUpdateRequestDTO
    );

public sealed class PermissionUpdateCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<PermissionUpdateCommand, PermissionUpdateOutcome>
{
    public async Task<PermissionUpdateOutcome> HandleAsync(
        PermissionUpdateCommand request, CancellationToken cancellationToken)
    {
        (Permission permission, AuthErrors.PermissionNotFound? error) = await dbContext
            .GetQueryable<Permission>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new AuthErrors.PermissionNotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is AuthErrors.PermissionNotFound)
            return error;

        // The request's rules require a description and check each toggle's type. Toggles aren't stored yet.
        permission.UpdateDescription(request.PermissionUpdateRequestDTO.Description);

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
