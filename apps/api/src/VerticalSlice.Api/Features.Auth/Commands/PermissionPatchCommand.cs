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
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Update part of a permission</summary>
/// <remarks>
/// Applies a JSON Merge Patch (application/merge-patch+json) to the permission: only the members sent change. Send its ETag
/// in <paramref name="IfMatch"/> to update only the version you read. Only a system admin can; anyone else gets a
/// <see cref="RequestErrors.Forbidden">403</see>.
/// </remarks>
[Authorize]
[PatchCommand(Routes.Permissions.Item)]
public sealed record PermissionPatchCommand(
        [FromRoute] PermissionId Id,
        [FromBody] PermissionPatchRequestDTO PermissionPatchRequestDTO,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : ISystemAdminRequest, IHasRequestPromises<PermissionPatchCommand>
{
    public static void Promises(RequestPromises<PermissionPatchCommand> it) => it
        .IsAbout<Permission>().SeenBy(Audience.SignedIn).OthersGet<AuthErrors.PermissionNotFound>()
        .IsSentBy(Audience.SystemAdmins)
        .Decides((permission, request, caller) =>
            permission.UpdateDescription(request.PermissionPatchRequestDTO.Description.Or(permission.Description)));
}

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

        // Changed by another request since the read is passed on as a 409, which says to read it again: a 404
        // would say it's gone.
        if (saveError is { } failed)
            return failed.PassOn<PermissionPatchOutcome>();

        return permission.ToPermissionViewModel();
    }
}
