using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using UserDeleteOutcome = Outcome<
    Done,
    UserErrors.NotFound,
    RequestErrors.PreconditionFailed,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed>;

[Authorize]
[DeleteCommand(
    route: Routes.Users.Item,
    summary: "Delete a user account",
    description: "Soft-deletes the user and frees their email for a new account. A user who is already deleted is a 404: a client retrying after a timeout should treat that as gone."
)]
public sealed record UserDeleteCommand(
        [FromRoute] ApplicationUserId Id,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    );

public sealed class UserDeleteCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<UserDeleteCommand, UserDeleteOutcome>
{
    public async Task<UserDeleteOutcome> HandleAsync(UserDeleteCommand request, CancellationToken cancellationToken)
    {
        (ApplicationUser user, UserErrors.NotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new UserErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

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
