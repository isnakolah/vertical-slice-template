using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using UserDeleteOutcome = Outcome<
    Done,
    UserErrors.NotFound,
    RequestErrors.Forbidden,
    RequestErrors.PreconditionFailed,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed>;

/// <summary>Delete your account</summary>
/// <remarks>
/// Soft-deletes your account and frees its email for a new one. Only you can delete your account: someone you can see is a
/// <see cref="RequestErrors.Forbidden">403</see>, anyone else a <see cref="UserErrors.NotFound">404</see>. An account that is
/// already deleted is a <see cref="UserErrors.NotFound">404</see>: a client retrying after a timeout should treat that as
/// gone.
/// </remarks>
[Authorize]
[DeleteCommand(Routes.Users.Item)]
public sealed record UserDeleteCommand(
        [FromRoute] ApplicationUserId Id,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : IHasRequestPromises<UserDeleteCommand>
{
    // An account is its owner's to close: not even a system admin may delete someone else's.
    public static void Promises(RequestPromises<UserDeleteCommand> promises) => promises
        .About<ApplicationUser, UserErrors.NotFound>(seenBy: Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins)
        .Allows(Audience.Itself)
        .Deletes();
}

public sealed class UserDeleteCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access,
        ICurrentUserService currentUser
    ) : IRequestHandler<UserDeleteCommand, UserDeleteOutcome>
{
    public async Task<UserDeleteOutcome> HandleAsync(UserDeleteCommand request, CancellationToken cancellationToken)
    {
        IQueryable<ApplicationUser> visibleUsers = await access.VisibleUsersAsync(cancellationToken);

        (ApplicationUser user, UserErrors.NotFound? error) = await visibleUsers
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new UserErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

        // An account is its owner's alone to delete.
        if (user.Id != currentUser.UserId)
            return new RequestErrors.Forbidden();

        RequestErrors.PreconditionFailed? stale = ETag.Check(request.IfMatch, user.Version);

        if (stale is RequestErrors.PreconditionFailed)
            return stale;

        // Frees the address for a new account: the unique index on Email covers deleted users too.
        user.Update(email: $"{user.Email}+deleted");

        dbContext.Delete(user);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                // Deleted by someone else in between: gone either way, but say so rather than claim the delete.
                .Replace((PersistenceErrors.Changed changed) => new UserErrors.NotFound(request.Id))
                .PassOn<UserDeleteOutcome>();

        return Done.Value;
    }
}
