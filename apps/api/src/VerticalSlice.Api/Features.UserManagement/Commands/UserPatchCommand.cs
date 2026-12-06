using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using UserPatchOutcome = Outcome<
    UserViewModel,
    UserErrors.NotFound,
    RequestErrors.Forbidden,
    UserErrors.DetailsTaken,
    RequestErrors.PreconditionFailed,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[PatchCommand(
    route: Routes.Users.Item,
    summary: "Update part of your profile",
    description: "Applies a JSON Merge Patch (application/merge-patch+json) to your profile: only the members sent change. Only you can change your profile: someone you can see is a 403, anyone else a 404. A 409 names each of the email and phone number that belongs to someone else. Send the user's ETag in If-Match to update only the version you read."
)]
public sealed record UserPatchCommand(
        [FromRoute] ApplicationUserId Id,
        [FromBody] UserPatchRequestDTO UserPatchRequest,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : IValidatable
{
    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

public sealed class UserPatchCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access,
        ICurrentUserService currentUser,
        IEventPublisher publisher
    ) : IRequestHandler<UserPatchCommand, UserPatchOutcome>
{
    public async Task<UserPatchOutcome> HandleAsync(UserPatchCommand request, CancellationToken cancellationToken)
    {
        IQueryable<ApplicationUser> visibleUsers = await access.VisibleUsersAsync(cancellationToken);

        (ApplicationUser user, UserErrors.NotFound? error) = await visibleUsers
            // Its roles, for the response's Role and RoleId.
            .Include(user => user.Roles)
                .ThenInclude(userRole => userRole.Role)
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new UserErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

        // A profile, its email above all, is its owner's alone: changing someone's email would hand over their account.
        if (user.Id != currentUser.UserId)
            return new RequestErrors.Forbidden();

        RequestErrors.PreconditionFailed? stale = ETag.Check(request.IfMatch, user.Version);

        if (stale is RequestErrors.PreconditionFailed)
            return stale;

        (UserViewModel updated, Errors<UserErrors.DetailsTaken, PersistenceErrors.ReferenceMissing, PersistenceErrors.Changed, PersistenceErrors.SaveFailed>? changeError) = await UserProfileChange.ApplyAsync(
            dbContext: dbContext,
            publisher: publisher,
            user: user,
            firstName: request.UserPatchRequest.FirstName.Or(user.FirstName),
            lastName: request.UserPatchRequest.LastName.Or(user.LastName),
            email: request.UserPatchRequest.Email.Or(user.Email),
            phoneNumber: request.UserPatchRequest.PhoneNumber.Or(user.PhoneNumber),
            cancellationToken: cancellationToken);

        if (changeError != null)
            return changeError switch
            {
                UserErrors.DetailsTaken detailsTaken => detailsTaken,
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        return updated;
    }
}
