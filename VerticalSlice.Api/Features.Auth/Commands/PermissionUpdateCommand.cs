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
        [FromRoute] PermissionId Id, 
        [FromBody] PermissionUpdateRequestDTO PermissionUpdateRequestDTO
    ) : IHttpRequest;

public sealed class PermissionUpdateCommandHandler(
        IApplicationDbContext dbContext
    ) : IHttpRequestHandler<PermissionUpdateCommand>
{
    public async Task<IResult> HandleAsync(PermissionUpdateCommand request, CancellationToken cancellationToken)
    {
        var permission = await dbContext
            .GetQueryable<Permission>()
            .FirstOrDefaultAsync(
                predicate: permission => permission.Id == request.Id.Value,
                cancellationToken: cancellationToken);

        if (permission is null)
        {
            return ApiResult.NotFound<object>("Permission not found.");
        }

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
