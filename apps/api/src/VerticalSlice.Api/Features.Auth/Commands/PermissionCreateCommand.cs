using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.Auth.ViewModels;
namespace VerticalSlice.Api.Features.Auth.Commands;

using PermissionCreateOutcome = Outcome<
    PermissionViewModel,
    AuthErrors.PermissionNameTaken,
    AuthErrors.RoleNotFound,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Create a permission</summary>
/// <remarks>
/// Creates a permission with its name, description, optional role and permission types, and returns it with its URL in
/// Location. A <see cref="AuthErrors.PermissionNameTaken">409</see> names a name that's already taken. Only a system admin
/// can; anyone else gets a <see cref="RequestErrors.Forbidden">403</see>.
/// </remarks>
[Authorize]
[CreateCommand(Routes.Permissions.Collection, location: Routes.Permissions.Item)]
public sealed record PermissionCreateCommand(
        [FromBody] PermissionCreateRequestDTO NewPermission
    ) : ISystemAdminRequest;

public sealed class PermissionCreateCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<PermissionCreateCommand, PermissionCreateOutcome>
{
    public async Task<PermissionCreateOutcome> HandleAsync(
        PermissionCreateCommand request, CancellationToken cancellationToken)
    {
        string name = request.NewPermission.Name.Trim().ToLowerInvariant();
        bool nameTaken = await dbContext
            .GetQueryable<Permission>()
            .AnyAsync(permission => permission.Name.ToLower().Trim() == name, cancellationToken);

        if (nameTaken)
            return new AuthErrors.PermissionNameTaken(NameTaken());

        Permission newPermission = Permission.Create(
            name: request.NewPermission.Name,
            description: request.NewPermission.Description);

        if (request.NewPermission.RoleId is RoleId roleId)
        {
            (Role role, AuthErrors.RoleNotFound? roleError) = await dbContext
                .GetQueryable<Role>()
                .FirstOrErrorAsync(
                    predicate: existing => existing.Id == roleId,
                    onMissing: () => new AuthErrors.RoleNotFound(roleId),
                    cancellationToken: cancellationToken);

            if (roleError is AuthErrors.RoleNotFound)
                return roleError;

            newPermission.AddRole(role);
        }

        // Permission types are checked by the request's rules; they aren't stored yet.

        dbContext.Add(newPermission);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                // Another request took the name between the check above and this insert: the same 409.
                PersistenceErrors.Duplicate => new AuthErrors.PermissionNameTaken(NameTaken()),
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return newPermission.ToPermissionViewModel() with
        {
            RoleId = request.NewPermission.RoleId is RoleId assignedRoleId ? (string)assignedRoleId : string.Empty,
        };
    }

    private static ValidationErrors NameTaken()
    {
        Rules clash = new Rules();
        clash.Add(nameof(PermissionCreateRequestDTO.Name), "A permission with this name already exists.");

        return clash.Errors;
    }
}
