using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using IConfigurationProvider = AutoMapper.IConfigurationProvider;

namespace VerticalSlice.Api.Features.UserManagement.Queries;

[Authorize]
[Query(
    route: Routes.Users.GetById,
    summary: "Get a user by ID",
    description: "Retrieves the user with the specified ID and returns a UserGetDTO representation."
)]
public sealed record UserGetByIdQuery(
        [FromRoute] ApplicationUserID Id
    ) : IHttpRequest<UserGetDTO>;

public class UserGetByIdQueryHandler(
        IApplicationDbContext context,
        IConfigurationProvider mapperCfg
    ) : IHttpRequestHandler<UserGetByIdQuery, UserGetDTO>
{
    public async Task<ApiResponse<UserGetDTO>> Handle(UserGetByIdQuery request, CancellationToken cancellationToken)
    {
        var user = await context.GetQueryable<ApplicationUser>()
            .Where(user => user.ID == request.Id)
            .ProjectTo<UserGetDTO>(mapperCfg)
            .FirstOrDefaultAsync(cancellationToken);

        return user is null 
            ? ApiResult.NotFound<UserGetDTO>()
            : ApiResult.Ok(user);
    }
}
