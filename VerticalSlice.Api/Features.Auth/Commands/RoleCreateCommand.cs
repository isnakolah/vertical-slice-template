using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

[Authorize]
[CreateCommand(
    route: Routes.Users.CreateRole,
    summary: "Create a new role within the current user's organization",
    description: "Accepts a RoleCreateDTO containing the role name and description, retrieves the organization from the current user context, and persists a new Role entity."
)]
public sealed record RoleCreateCommand(
        [FromBody] RoleCreateDTO RoleCreateDTO
    ) : IHttpRequest;
 
public sealed class RoleCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService
    ) : IHttpRequestHandler<RoleCreateCommand>
{
    public async Task<IResult> HandleAsync(RoleCreateCommand request, CancellationToken cancellationToken)
    {
        var organization = await dbContext.GetQueryable<Organization>()
            .FirstOrDefaultAsync(org => org.Id == currentUserService.OrganizationId, cancellationToken);
        
        if (organization is null)
        {
            return ApiResult.BadRequest($"Organization with ID {currentUserService.OrganizationId} not found");
        }

        var name = request.RoleCreateDTO.Name.ToLower();
        var nameTaken = await dbContext
            .GetQueryable<Role>()
            .AnyAsync(role => role.Organization.Id == organization.Id && role.Name.ToLower() == name, cancellationToken);

        if (nameTaken)
        {
            return ApiResult.Conflict<object>(ValidationErrors.For("name", "Your organization already has a role with this name."));
        }

        var newRole = Role.Create(
            name: request.RoleCreateDTO.Name,
            description: request.RoleCreateDTO.Description,
            organization: organization);

        dbContext.Add(newRole);

        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiResult.Ok();
    }
}
