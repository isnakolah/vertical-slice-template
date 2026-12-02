using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

using UserGetByIdOutcome = Outcome<
    UserViewModel,
    UserErrors.NotFound>;

[Authorize]
[Query(
    route: Routes.Users.Item,
    summary: "Get a user by ID",
    description: "Returns the user with the ID, with its version in ETag. Send that ETag in If-None-Match to get 304 when it hasn't changed."
)]
public sealed record UserGetByIdQuery(
        [FromRoute] ApplicationUserId Id
    );

public sealed class UserGetByIdQueryHandler(
        IApplicationDbContext context
    ) : IRequestHandler<UserGetByIdQuery, UserGetByIdOutcome>
{
    public async Task<UserGetByIdOutcome> HandleAsync(UserGetByIdQuery request, CancellationToken cancellationToken)
    {
        (UserViewModel user, UserErrors.NotFound? error) = await context
            .GetQueryable<ApplicationUser>()
            .Where(user => user.Id == request.Id)
            .ProjectToUserViewModel()
            .FirstOrErrorAsync(
                predicate: _ => true,
                onMissing: () => new UserErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

        return user;
    }
}
