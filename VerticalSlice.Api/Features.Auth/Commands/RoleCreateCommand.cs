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

[Authorize]
[CreateCommand(
    route: Routes.Roles.Collection,
    summary: "Create a role",
    description: "Creates a role in the current user's organization and returns it with its URL in Location. A 409 names a name the organization already uses.",
    location: Routes.Roles.Item
)]
public sealed record RoleCreateCommand(
        [FromBody] RoleCreateDTO RoleCreateDTO
    );

public sealed class RoleCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService
    ) : IRequestHandler<RoleCreateCommand, RoleCreateOutcome>
{
    public async Task<RoleCreateOutcome> HandleAsync(
        RoleCreateCommand request, CancellationToken cancellationToken)
    {
        // The tenant filter hides organizations the caller isn't an active member of.
        (Organization organization, AuthErrors.OrganizationNotFound? error) = await dbContext
            .GetQueryable<Organization>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == currentUserService.OrganizationId,
                onMissing: () => new AuthErrors.OrganizationNotFound(currentUserService.OrganizationId),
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

        if (saveError != null)
            return saveError switch
            {
                // Another request took the name between the check above and this insert: the same 409.
                PersistenceErrors.Duplicate => new AuthErrors.RoleNameTaken(NameTaken()),
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return newRole.ToRoleViewModel();
    }

    private static ValidationErrors NameTaken()
    {
        Rules clash = new Rules();
        clash.Add(nameof(RoleCreateDTO.Name), "Your organization already has a role with this name.");

        return clash.Errors;
    }
}
