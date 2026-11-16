using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Queries;

[Authorize]
[Query(
    route: Routes.Users.GetCurrent,
    summary: "Get the current authenticated user",
    description: "Retrieves the profile of the currently authenticated user based on their authentication token."
)]
public sealed record UserGetCurrentQuery
    : IHttpRequest<UserGetDTO>;

public sealed class UserGetCurrentQueryHandler(
        ICurrentUserService currentUser,
        IApplicationDbContext dbContext,
        IMapper mapper
    ) : IHttpRequestHandler<UserGetCurrentQuery, UserGetDTO>
{
    public async Task<ApiResponse<UserGetDTO>> Handle(UserGetCurrentQuery request, CancellationToken cancellationToken)
    {
        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(u => u.ID == currentUser.UserID)
            .ProjectTo<UserGetDTO>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);
        
        return user is null
            ? ApiResult.NotFound<UserGetDTO>("User not found") 
            : ApiResult.Ok(user);
    }
}
