using VerticalSlice.Api.Features.UserManagement.Entities;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Queries;

using UserGetCurrentOutcome = Outcome<
    UserViewModel,
    UserErrors.NotFound>;

/// <summary>Get the current authenticated user</summary>
/// <remarks>Retrieves the profile of the currently authenticated user based on their authentication token.</remarks>
[Authorize]
[Query(Routes.Users.Current)]
public sealed record UserGetCurrentQuery : IHasRequestPromises<UserGetCurrentQuery>
{
    public static void Promises(RequestPromises<UserGetCurrentQuery> promises) => promises
        .Allows(Audience.SignedIn)
        .Answers();
}

public sealed class UserGetCurrentQueryHandler(
        ICurrentUserService currentUser,
        IApplicationDbContext dbContext
    ) : IRequestHandler<UserGetCurrentQuery, UserGetCurrentOutcome>
{
    public async Task<UserGetCurrentOutcome> HandleAsync(UserGetCurrentQuery request, CancellationToken cancellationToken)
    {
        // A token whose user is gone stays the 404 this endpoint has always sent, not CurrentUserErrors.NotFound (401).
        (UserViewModel user, UserErrors.NotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(existing => existing.Id == currentUser.UserId)
            .ProjectToUserViewModel()
            .FirstOrErrorAsync(
                predicate: _ => true,
                onMissing: () => new UserErrors.NotFound(currentUser.UserId),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

        return user;
    }
}
