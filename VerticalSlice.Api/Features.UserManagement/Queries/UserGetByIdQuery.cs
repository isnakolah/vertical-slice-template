using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using IConfigurationProvider = AutoMapper.IConfigurationProvider;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

[Authorize]
[Query(
    route: Routes.Users.GetById,
    summary: "Get a user by ID",
    description: "Retrieves the user with the specified ID and returns a UserViewModel representation."
)]
public sealed record UserGetByIdQuery(
        [FromRoute] ApplicationUserId Id
    ) : IHttpRequest<UserViewModel>;

public class UserGetByIdQueryHandler(
        IApplicationDbContext context,
        IConfigurationProvider mapperCfg
    ) : IHttpRequestHandler<UserGetByIdQuery, UserViewModel>
{
    public async Task<ApiResponse<UserViewModel>> HandleAsync(UserGetByIdQuery request, CancellationToken cancellationToken)
    {
        var user = await context.GetQueryable<ApplicationUser>()
            .Where(user => user.Id == request.Id)
            .ProjectTo<UserViewModel>(mapperCfg)
            .FirstOrDefaultAsync(cancellationToken);

        return user is null 
            ? ApiResult.NotFound<UserViewModel>()
            : ApiResult.Ok(user);
    }
}
