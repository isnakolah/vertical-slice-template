using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using UserDeleteOutcome = Outcome<
    Ok,
    UserErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed>;

[Authorize]
[DeleteCommand(
    route: Routes.Users.Delete,
    summary: "Delete a user account",
    description: "Accepts a user ID as a route parameter, deletes the corresponding user from the database, and returns an OK result."
)]
public sealed record UserDeleteCommand(
        [FromRoute] ApplicationUserId Id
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

        return TypedResults.Ok();
    }
}
