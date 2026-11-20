using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace VerticalSlice.Api.Features.UserManagement.Queries;

[Authorize]
[Query(
    route: Routes.Users.GetPermissions,
    summary: "Get permissions for a user",
    description: "Retrieves the list of permissions assigned to the specified user."
)]
public sealed record UserGetPermissionsQuery(
        [FromRoute] ApplicationUserId UserId
    ) : IHttpRequest<IEnumerable<PermissionGetDto>>;
    
public sealed class UserGetPermissionQueryHandler(
        IApplicationDbContext dbContext,
        IMemoryCache cache,
        IMapper mapper
    ) : IHttpRequestHandler<UserGetPermissionsQuery, IEnumerable<PermissionGetDto>>
{
    public async Task<ApiResponse<IEnumerable<PermissionGetDto>>> Handle(UserGetPermissionsQuery request, CancellationToken cancellationToken)
    {
        var key = $"{request.UserId}-user-permissions";

        if (cache.TryGetValue<PermissionGetDto[]>(key, out var userPermissions) && userPermissions is {Length: >0})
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
            .ProjectTo<PermissionGetDto>(mapper.ConfigurationProvider)
            .ToArrayAsync(cancellationToken);

        cache.Set(key, userPermissions);

        return ApiResult.Ok(userPermissions.AsEnumerable());
    }
}

public sealed class UserGetPermissionQueryValidator
    : AbstractValidator<UserGetPermissionsQuery>
{
    public UserGetPermissionQueryValidator(IApplicationDbContext dbContext)
    {
        RuleFor(query => query.UserId)
            .MustAsync(async (id, cancellationToken) =>
            {
                return await dbContext
                    .GetQueryable<ApplicationUser>()
                    .Where(user => user.IsActive)
                    .AnyAsync(user => user.Id == id, cancellationToken);
            }).WithMessage("User's id, must be of a valid user");
    }
}