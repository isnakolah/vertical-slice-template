using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.Auth.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

using UserGetPermissionsOutcome = Outcome<
    Page<PermissionViewModel>,
    UserErrors.NotFound>;

/// <summary>Get permissions for a user</summary>
/// <remarks>
/// Returns the permissions the user holds through their roles, as { <see cref="Page{T}.Data"/> }. The list isn't paged. You
/// can read your own; someone else's needs an admin of an organization they belong to, or a system admin. A user you can see
/// but don't manage is a <see cref="RequestErrors.Forbidden">403</see>, anyone else a
/// <see cref="UserErrors.NotFound">404</see>.
/// </remarks>
[Authorize]
[Query(Routes.Users.Permissions)]
public sealed record UserGetPermissionsQuery(
        [FromRoute] ApplicationUserId UserId
    ) : ISelfOrAdminRequest, IHasRequestPromises<UserGetPermissionsQuery>
{
    // An inactive user has no permissions to show, so is answered as one that doesn't exist.
    public static void Promises(RequestPromises<UserGetPermissionsQuery> promises) => promises
        .About<ApplicationUser, UserErrors.NotFound>(seenBy: Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins)
        .Allows(Audience.Itself | Audience.ItsAdmins | Audience.SystemAdmins)
        .ReadsIf((user, request, caller) => user.IsActive ? null : new UserErrors.NotFound(user.Id));
}

public sealed class UserGetPermissionQueryHandler(
        IApplicationDbContext dbContext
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

        // Read each time: a permission taken away must be gone from the next answer.
        PermissionViewModel[] userPermissions = await dbContext
            .GetQueryable<UserRole>()
            .Include(userRole => userRole.Role)
                .ThenInclude(role => role.Permissions)
                    .ThenInclude(rolePermissions => rolePermissions.Permission)
            .Where(userRole => userRole.ApplicationUserId == request.UserId)
            .SelectMany(userRole => userRole.Role.Permissions)
            .Select(rolePermission => rolePermission.Permission)
            .ProjectToPermissionViewModel()
            .ToArrayAsync(cancellationToken);

        return Page.Of(userPermissions);
    }
}
