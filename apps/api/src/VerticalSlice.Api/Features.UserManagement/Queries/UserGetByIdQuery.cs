using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

using UserGetByIdOutcome = Outcome<
    UserViewModel,
    UserErrors.NotFound>;

/// <summary>Get a user by ID</summary>
/// <remarks>
/// Returns yourself, or someone in an organization you belong to, with their version in ETag. Anyone else is a
/// <see cref="UserErrors.NotFound">404</see>, the same as an ID that doesn't exist. Send that ETag in If-None-Match to get
/// 304 when it hasn't changed.
/// </remarks>
[Authorize]
[Query(Routes.Users.Item)]
public sealed record UserGetByIdQuery(
        [FromRoute] ApplicationUserId Id
    ) : IHasRequestPromises<UserGetByIdQuery>
{
    public static void Promises(RequestPromises<UserGetByIdQuery> it) => it
        .IsAbout<ApplicationUser>().SeenBy(Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins).OthersGet<UserErrors.NotFound>()
        .IsSentBy(Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins)
        .Reads();
}

public sealed class UserGetByIdQueryHandler(
        ICurrentUserAccess access
    ) : IRequestHandler<UserGetByIdQuery, UserGetByIdOutcome>
{
    public async Task<UserGetByIdOutcome> HandleAsync(UserGetByIdQuery request, CancellationToken cancellationToken)
    {
        IQueryable<ApplicationUser> visibleUsers = await access.VisibleUsersAsync(cancellationToken);

        (UserViewModel user, UserErrors.NotFound? error) = await visibleUsers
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
