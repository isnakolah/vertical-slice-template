using VerticalSlice.Api.Features.Auth.ViewModels;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Commands;

using PermissionPatchOutcome = Outcome<
    PermissionViewModel,
    AuthErrors.PermissionNotFound,
    RequestErrors.PreconditionFailed,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[PatchCommand(
    route: Routes.Permissions.Item,
    summary: "Update part of a permission",
    description: "Applies a JSON Merge Patch (application/merge-patch+json) to the permission: only the members sent change. Send its ETag in If-Match to update only the version you read. Only a system admin can; anyone else gets a 403."
)]
public sealed record PermissionPatchCommand(
        [FromRoute] PermissionId Id,
        [FromBody] PermissionPatchRequestDTO PermissionPatchRequestDTO,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : ISystemAdminRequest;

public sealed class PermissionPatchCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<PermissionPatchCommand, PermissionPatchOutcome>
{
    public async Task<PermissionPatchOutcome> HandleAsync(
        PermissionPatchCommand request, CancellationToken cancellationToken)
    {
        (Permission permission, AuthErrors.PermissionNotFound? error) = await dbContext
            .GetQueryable<Permission>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new AuthErrors.PermissionNotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is AuthErrors.PermissionNotFound)
            return error;

        RequestErrors.PreconditionFailed? stale = ETag.Check(request.IfMatch, permission.Version);

        if (stale is RequestErrors.PreconditionFailed)
            return stale;

        // The request's rules check the description and each permission type. Permission types aren't stored yet.
        permission.UpdateDescription(request.PermissionPatchRequestDTO.Description.Or(permission.Description));

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Changed or deleted by another request since the read.
                PersistenceErrors.Changed => new AuthErrors.PermissionNotFound(request.Id),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return permission.ToPermissionViewModel();
    }
}
