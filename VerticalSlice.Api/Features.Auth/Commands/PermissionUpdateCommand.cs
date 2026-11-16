using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Auth.Commands;

[Authorize]
[UpdateCommand(
    route: Routes.Users.UpdatePermission,
    summary: "Update an existing permission",
    description: "Updates a permission’s description and toggles the specified permission type flag."
)]
public sealed record PermissionUpdateCommand(
        [FromRoute] PermissionID Id, 
        [FromBody] PermissionUpdateRequestDTO PermissionUpdateRequestDTO
    ) : IHttpRequest;

public sealed class PermissionUpdateCommandHandler(
        IApplicationDbContext dbContext
    ) : IHttpRequestHandler<PermissionUpdateCommand>
{
    public async Task<IResult> Handle(PermissionUpdateCommand request, CancellationToken cancellationToken)
    {
        var permission = await dbContext
            .GetQueryable<Permission>()
            .FirstAsync(
                predicate: permission => permission.ID == request.Id.Value,
                cancellationToken: cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.PermissionUpdateRequestDTO.Description))
        {
            permission.UpdateDescription(request.PermissionUpdateRequestDTO.Description);

            var toggles = request.PermissionUpdateRequestDTO.PermissionTypeToggles;

            if (toggles != null && toggles.Count != 0)
            {
                foreach (var keyValuePair in toggles!)
                {
                    if (Enum.TryParse<PermissionType>(keyValuePair.Key, true, out var permType))
                    {
                        // permission.TogglePermissionType(permType, keyValuePair.Value);
                    }
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok();
    }
}

public sealed class PermissionUpdateCommandValidator 
    : AbstractValidator<PermissionUpdateCommand>
{
    public PermissionUpdateCommandValidator(ApplicationDbContext dbContext)
    {
        RuleFor(command => command.Id)
            .MustAsync(async (id, cancellationToken) =>
            {
                return await dbContext
                    .GetQueryable<Permission>()
                    .AnyAsync(permission => permission.ID == id, cancellationToken);
            }).WithMessage("Permission with Id '{PropertyValue}' does not exist.");

        RuleFor(command => command.PermissionUpdateRequestDTO)
            .SetValidator(new PermissionUpdateRequestDTOValidator());
    }
}