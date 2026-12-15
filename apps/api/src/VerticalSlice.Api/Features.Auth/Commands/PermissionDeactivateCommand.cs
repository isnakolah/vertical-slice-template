using VerticalSlice.Api.Features.Auth.ViewModels;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Commands;

using PermissionDeactivateOutcome = Outcome<
    PermissionViewModel,
    AuthErrors.PermissionNotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed>;

/// <summary>Deactivate a permission</summary>
/// <remarks>
/// Deactivates the permission and returns it. A permission that's already inactive is returned unchanged, so the call is safe
/// to retry. Only a system admin can; anyone else gets a <see cref="RequestErrors.Forbidden">403</see>.
/// </remarks>
[Authorize]
[ActionCommand(Routes.Permissions.Deactivate)]
public sealed record PermissionDeactivateCommand(
        [FromRoute] PermissionId Id
    ) : ISystemAdminRequest;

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

        // The target state already holds: nothing to save.
        if (!permission.IsActive)
            return permission.ToPermissionViewModel();

        permission.Deactivate();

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
