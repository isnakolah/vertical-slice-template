using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using UserActivateOutcome = Outcome<
    UserViewModel,
    UserErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[ActionCommand(
    route: Routes.Users.Activate,
    summary: "Activate a user account",
    description: "Activates the user and returns them. Activating a user who is already active succeeds without a change, so the call is safe to retry."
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
            .Include(user => user.Roles)
                .ThenInclude(userRole => userRole.Role)
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new UserErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

        // The target state already holds: answer as an activation would, without sending the activation email again.
        if (user.IsActive)
            return user.ToUserViewModel();

        user.Activate();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate duplicate => duplicate,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Changed or deleted by another request since the read.
                PersistenceErrors.Changed => new UserErrors.NotFound(request.Id),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return user.ToUserViewModel();
    }
}
