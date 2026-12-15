using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using UserActivateOutcome = Outcome<
    UserViewModel,
    UserErrors.NotFound,
    RequestErrors.Forbidden,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Activate a member's account</summary>
/// <remarks>
/// Activates the user, and their pending membership of each organization you manage, and returns them. Needs an admin of an
/// organization they belong to, or a system admin: a user you can see but don't manage is a
/// <see cref="RequestErrors.Forbidden">403</see>, anyone else a <see cref="UserErrors.NotFound">404</see>. Activating a user
/// who is already active succeeds without a change, so the call is safe to retry.
/// </remarks>
[Authorize]
[ActionCommand(Routes.Users.Activate)]
public sealed record UserActivateCommand(
        [FromRoute] ApplicationUserId Id
    ) : IValidatable
{
    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

public sealed class UserActivateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access
    ) : IRequestHandler<UserActivateCommand, UserActivateOutcome>
{
    public async Task<UserActivateOutcome> HandleAsync(UserActivateCommand request, CancellationToken cancellationToken)
    {
        IQueryable<ApplicationUser> visibleUsers = await access.VisibleUsersAsync(cancellationToken);

        (ApplicationUser user, UserErrors.NotFound? error) = await visibleUsers
            .Include(user => user.Roles)
                .ThenInclude(userRole => userRole.Role)
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new UserErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

        RequestErrors.Forbidden? forbidden = await access.RequireAdminOfAsync(user.Id, cancellationToken);

        if (forbidden is RequestErrors.Forbidden)
            return forbidden;

        // A new member's membership waits for this too, and until it's active they can't see their organization.
        IQueryable<OrganizationUser> managedMemberships = await access.ManagedMembershipsAsync(cancellationToken);

        OrganizationUser[] pending = await managedMemberships
            .Where(membership => membership.UserId == user.Id && membership.Status == OrganizationUserStatus.Pending)
            .ToArrayAsync(cancellationToken);

        // The target state already holds: answer as an activation would, without sending the activation email again.
        if (user.IsActive && pending.Length == 0)
            return user.ToUserViewModel();

        if (!user.IsActive)
            user.Activate();

        foreach (OrganizationUser membership in pending)
            membership.Activate();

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
