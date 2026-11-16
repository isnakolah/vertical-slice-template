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
    public async Task<IResult> Handle(RoleCreateCommand request, CancellationToken cancellationToken)
    {
        var organization = await dbContext.GetQueryable<Organization>()
            .FirstOrDefaultAsync(org => org.ID == currentUserService.OrganizationID, cancellationToken);
        
        if (organization is null)
        {
            return ApiResult.BadRequest($"Organization with ID {currentUserService.OrganizationID} not found");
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

public sealed class RoleCreateCommandValidator
    : AbstractValidator<RoleCreateCommand>
{
    public RoleCreateCommandValidator(ICurrentUserService currentUserService, IApplicationDbContext dbContext)
    {
        RuleFor(command => command.RoleCreateDTO).SetValidator(new RoleCreateDTOValidator(currentUserService, dbContext));
    }
}