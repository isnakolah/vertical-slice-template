using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.Auth.ViewModels;

namespace VerticalSlice.Api.Features.Auth.Commands;

using RoleCreateOutcome = Outcome<
    RoleViewModel,
    AuthErrors.OrganizationNotFound,
    AuthErrors.RoleNameTaken,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Create a role</summary>
/// <remarks>
/// Creates a role in an organization (<see cref="RoleCreateDTO.OrganizationId"/>, or the one you're signed in to) and returns
/// it with its URL in Location. A <see cref="AuthErrors.RoleNameTaken">409</see> names a name the organization already uses.
/// Only a system admin can create roles; anyone else gets a <see cref="RequestErrors.Forbidden">403</see>.
/// </remarks>
[Authorize]
[CreateCommand(Routes.Roles.Collection, location: Routes.Roles.Item)]
public sealed record RoleCreateCommand(
        [FromBody] RoleCreateDTO RoleCreateDTO
    ) : ISystemAdminRequest, IHasRequestPromises<RoleCreateCommand>
{
    // In the organization the body names, or else the one the caller's access token is for.
    public static void Promises(RequestPromises<RoleCreateCommand> promises) => promises
        .Allows(Audience.SystemAdmins)
        .Creates((request, caller) => Role.Create(
            request.RoleCreateDTO.Name,
            request.RoleCreateDTO.Description,
            caller.Find<Organization>(request.RoleCreateDTO.OrganizationId ?? caller.OrganizationId)));
}

public sealed class RoleCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access,
        ICurrentUserService currentUserService
    ) : IRequestHandler<RoleCreateCommand, RoleCreateOutcome>
{
    public async Task<RoleCreateOutcome> HandleAsync(
        RoleCreateCommand request, CancellationToken cancellationToken)
    {
        OrganizationId organizationId = request.RoleCreateDTO.OrganizationId ?? currentUserService.OrganizationId;

        IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

        (Organization organization, AuthErrors.OrganizationNotFound? error) = await visibleOrganizations
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == organizationId,
                onMissing: () => new AuthErrors.OrganizationNotFound(organizationId),
                cancellationToken: cancellationToken);

        if (error is AuthErrors.OrganizationNotFound)
            return error;

        string name = request.RoleCreateDTO.Name.ToLower();
        bool nameTaken = await dbContext
            .GetQueryable<Role>()
            .AnyAsync(role => role.Organization.Id == organization.Id && role.Name.ToLower() == name, cancellationToken);

        if (nameTaken)
            return new AuthErrors.RoleNameTaken(NameTaken());

        Role newRole = Role.Create(
            name: request.RoleCreateDTO.Name,
            description: request.RoleCreateDTO.Description,
            organization: organization);

        dbContext.Add(newRole);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                // Another request took the name between the check above and this insert: the same 409.
                .Replace((PersistenceErrors.Duplicate duplicate) => new AuthErrors.RoleNameTaken(NameTaken()))
                .PassOn<RoleCreateOutcome>();

        return newRole.ToRoleViewModel();
    }

    private static ValidationErrors NameTaken()
    {
        Rules clash = new Rules();
        clash.Add(nameof(RoleCreateDTO.Name), "Your organization already has a role with this name.");

        return clash.Errors;
    }
}
