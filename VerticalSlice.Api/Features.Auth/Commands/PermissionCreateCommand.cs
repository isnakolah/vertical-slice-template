using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

[Authorize]
[CreateCommand(
    route: Routes.Users.CreatePermission,
    summary: "Create a new permission",
    description: "Creates a permission with its name, description, optional role assignment, and specified permission types."
)]
public sealed record PermissionCreateCommand(
        [FromBody] PermissionCreateRequestDto NewPermission
    ) : IHttpRequest;

public sealed class PermissionCreateCommandHandler(
        IApplicationDbContext dbContext,
        IMapper mapper
    ) : IHttpRequestHandler<PermissionCreateCommand>
{
    public async Task<IResult> Handle(PermissionCreateCommand request, CancellationToken cancellationToken)
    {
        var newPermission = Permission.Create(
            name: request.NewPermission.Name,
            description: request.NewPermission.Description);

        if (request.NewPermission.RoleId.HasValue)
        {
            var role = await dbContext
                .GetQueryable<Role>()
                .FirstOrDefaultAsync(
                    role => role.Id.Value == request.NewPermission.RoleId.Value,
                    cancellationToken);

            if (role is null)
            {
                return ApiResult.BadRequest($"Role with ID {request.NewPermission.RoleId.Value} not found");
            }

            newPermission.AddRole(role);
        }

        if (request.NewPermission.PermissionTypes.Length != 0)
        {
            foreach (var typeString in request.NewPermission.PermissionTypes)
            {
                if (!Enum.TryParse<PermissionType>(typeString, true, out var permissionType))
                {
                    return ApiResult.BadRequest($"Invalid permission type: {typeString}");
                }
                // newPermission.AddPermissionType(permissionType);
            }
        }

        dbContext.Add(newPermission);

        await dbContext.SaveChangesAsync(cancellationToken);

        var permissionDto = mapper.Map<PermissionGetDto>(newPermission);

        return TypedResults.Ok(ApiResult.Ok(permissionDto));
    }
}

public sealed class PermissionCreateCommandValidator 
    : AbstractValidator<PermissionCreateCommand>
{
    public PermissionCreateCommandValidator(ApplicationDbContext dbContext)
    {
        RuleFor(command => command.NewPermission)
            .SetValidator(new PermissionCreateRequestDtoValidator(dbContext));
    }
}