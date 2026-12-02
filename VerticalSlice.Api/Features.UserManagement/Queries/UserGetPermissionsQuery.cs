using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

using VerticalSlice.Api.Features.Auth.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

using UserGetPermissionsOutcome = Outcome<
    Page<PermissionViewModel>,
    UserErrors.NotFound>;

[Authorize]
[Query(
    route: Routes.Users.Permissions,
    summary: "Get permissions for a user",
    description: "Returns the permissions the user holds through their roles, as { data }. The list isn't paged."
)]
public sealed record UserGetPermissionsQuery(
        [FromRoute] ApplicationUserId UserId
    );

public sealed class UserGetPermissionQueryHandler(
        IApplicationDbContext dbContext,
        IMemoryCache cache
    ) : IRequestHandler<UserGetPermissionsQuery, UserGetPermissionsOutcome>
{
    public async Task<UserGetPermissionsOutcome> HandleAsync(UserGetPermissionsQuery request, CancellationToken cancellationToken)
    {
        bool isActiveUser = await dbContext
            .GetQueryable<ApplicationUser>()
            .AnyAsync(user => user.Id == request.UserId && user.IsActive, cancellationToken);

        // An inactive user's permissions are as unavailable as a missing user's.
        if (!isActiveUser)
            return new UserErrors.NotFound(request.UserId);

        string key = $"{request.UserId}-user-permissions";

        if (cache.TryGetValue<PermissionViewModel[]>(key, out PermissionViewModel[]? userPermissions) && userPermissions is {Length: >0})
            return Page.Of(userPermissions);

        userPermissions = await dbContext
            .GetQueryable<UserRole>()
            .Include(userRole => userRole.Role)
                .ThenInclude(role => role.Permissions)
                    .ThenInclude(rolePermissions => rolePermissions.Permission)
            .Where(userRole => userRole.ApplicationUserId == request.UserId)
            .SelectMany(userRole => userRole.Role.Permissions)
            .Select(rolePermission => rolePermission.Permission)
            .ProjectToPermissionViewModel()
            .ToArrayAsync(cancellationToken);

        cache.Set(key, userPermissions);

        return Page.Of(userPermissions);
    }
}
