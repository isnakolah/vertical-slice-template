using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using UserActivateOutcome = Outcome<
    Ok,
    UserErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[CreateCommand(
    route: Routes.Users.Activate,
    summary: "Activate a user account",
    description: "Accepts a user ID as a route parameter, finds and activates the corresponding user in the database, and returns an OK result."
)]
public sealed record UserActivateCommand(
        [FromRoute] ApplicationUserId Id
    ) : IValidatable
{
    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

public sealed class UserActivateCommandHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<UserActivateCommand, UserActivateOutcome>
{
    public async Task<UserActivateOutcome> HandleAsync(UserActivateCommand request, CancellationToken cancellationToken)
    {
        (ApplicationUser user, UserErrors.NotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new UserErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

        user.Activate();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Users have no concurrency token, so a change since the read means the user was deleted.
                PersistenceErrors.Changed => new UserErrors.NotFound(request.Id),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return TypedResults.Ok();
    }
}
