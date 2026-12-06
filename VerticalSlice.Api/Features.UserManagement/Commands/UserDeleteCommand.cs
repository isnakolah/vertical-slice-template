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

[Authorize]
[DeleteCommand(
    route: Routes.Users.Item,
    summary: "Delete your account",
    description: "Soft-deletes your account and frees its email for a new one. Only you can delete your account: someone you can see is a 403, anyone else a 404. An account that is already deleted is a 404: a client retrying after a timeout should treat that as gone."
)]
public sealed record UserDeleteCommand(
        [FromRoute] ApplicationUserId Id,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    );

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

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Deleted by someone else in between: gone either way, but say so rather than claim the delete.
                PersistenceErrors.Changed => new UserErrors.NotFound(request.Id),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return Done.Value;
    }
}
