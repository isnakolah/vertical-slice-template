using VerticalSlice.Api.Features.Auth.ViewModels;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Commands;

using PermissionActivateOutcome = Outcome<
    PermissionViewModel,
    AuthErrors.PermissionNotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>Activate a permission</summary>
/// <remarks>
/// Activates the permission and returns it. A permission that's already active is returned unchanged, so the call is safe to
/// retry. Only a system admin can; anyone else gets a <see cref="RequestErrors.Forbidden">403</see>.
/// </remarks>
[Authorize]
[ActionCommand(Routes.Permissions.Activate)]
public sealed record PermissionActivateCommand(
        [FromRoute] PermissionId Id
    ) : ISystemAdminRequest, IHasRequestPromises<PermissionActivateCommand>
{
    public static void Promises(RequestPromises<PermissionActivateCommand> it) => it
        .IsAbout<Permission>()
            .SeenBy(Audience.SignedIn)
            .OthersGet<AuthErrors.PermissionNotFound>()
        .IsSentBy(Audience.SystemAdmins)
        .Does((permission, request, caller) => permission.Activate())
            .SentAgain().ChangesNothing();
}

public sealed class PermissionActivateCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<PermissionActivateCommand, PermissionActivateOutcome>
{
    public async Task<PermissionActivateOutcome> HandleAsync(
        PermissionActivateCommand request, CancellationToken cancellationToken)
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
        if (permission.IsActive)
            return permission.ToPermissionViewModel();

        permission.Activate();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        // Changed by another request since the read is passed on as a 409, which says to read it again: a 404
        // would say it's gone.
        if (saveError is { } failed)
            return failed.PassOn<PermissionActivateOutcome>();

        return permission.ToPermissionViewModel();
    }
}
