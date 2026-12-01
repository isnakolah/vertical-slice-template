using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

[Authorize]
[Query(
    route: Routes.Users.GetCurrent,
    summary: "Get the current authenticated user",
    description: "Retrieves the profile of the currently authenticated user based on their authentication token."
)]
public sealed record UserGetCurrentQuery
    : IHttpRequest<UserViewModel>;

public sealed class UserGetCurrentQueryHandler(
        ICurrentUserService currentUser,
        IApplicationDbContext dbContext,
        IMapper mapper
    ) : IHttpRequestHandler<UserGetCurrentQuery, UserViewModel>
{
    public async Task<ApiResponse<UserViewModel>> HandleAsync(UserGetCurrentQuery request, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(u => u.Id == currentUser.UserId)
            .ProjectTo<UserViewModel>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);
        
        return user is null
            ? ApiResult.NotFound<UserViewModel>("User not found") 
            : ApiResult.Ok(user);
    }
}
