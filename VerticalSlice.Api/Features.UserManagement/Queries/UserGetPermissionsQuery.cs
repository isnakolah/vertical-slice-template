using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

using VerticalSlice.Api.Features.Auth.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

[Authorize]
[Query(
    route: Routes.Users.GetPermissions,
    summary: "Get permissions for a user",
    description: "Retrieves the list of permissions assigned to the specified user."
)]
public sealed record UserGetPermissionsQuery(
        [FromRoute] ApplicationUserId UserId
    ) : IHttpRequest<IEnumerable<PermissionViewModel>>;
    
public sealed class UserGetPermissionQueryHandler(
        IApplicationDbContext dbContext,
        IMemoryCache cache,
        IMapper mapper
    ) : IHttpRequestHandler<UserGetPermissionsQuery, IEnumerable<PermissionViewModel>>
{
    public async Task<ApiResponse<IEnumerable<PermissionViewModel>>> HandleAsync(UserGetPermissionsQuery request, CancellationToken cancellationToken)
    {
        var isActiveUser = await dbContext
            .GetQueryable<ApplicationUser>()
            .AnyAsync(user => user.Id == request.UserId && user.IsActive, cancellationToken);

        if (!isActiveUser)
        {
            return ApiResult.NotFound<IEnumerable<PermissionViewModel>>("User not found.");
        }

        var key = $"{request.UserId}-user-permissions";

        if (cache.TryGetValue<PermissionViewModel[]>(key, out var userPermissions) && userPermissions is {Length: >0})
        {
            return ApiResult.Ok(userPermissions.AsEnumerable());
        }

        userPermissions = await dbContext
            .GetQueryable<UserRole>()
            .Include(userRole => userRole.Role)
                .ThenInclude(role => role.Permissions)
                    .ThenInclude(rolePermissions => rolePermissions.Permission)
            .Where(userRole => userRole.ApplicationUserId == request.UserId)
            .SelectMany(userRole => userRole.Role.Permissions)
            .Select(rolePermission => rolePermission.Permission)
            .ProjectTo<PermissionViewModel>(mapper.ConfigurationProvider)
            .ToArrayAsync(cancellationToken);

        cache.Set(key, userPermissions);

        return ApiResult.Ok(userPermissions.AsEnumerable());
    }
}
