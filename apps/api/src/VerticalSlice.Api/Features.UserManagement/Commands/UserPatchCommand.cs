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

/// <summary>Update part of your profile</summary>
/// <remarks>
/// Applies a JSON Merge Patch (application/merge-patch+json) to your profile: only the members sent change. Only you can
/// change your profile: someone you can see is a <see cref="RequestErrors.Forbidden">403</see>, anyone else a
/// <see cref="UserErrors.NotFound">404</see>. A <see cref="UserErrors.DetailsTaken">409</see> names each of the email and
/// phone number that belongs to someone else. Send the user's ETag in <paramref name="IfMatch"/> to update only the version
/// you read.
/// </remarks>
[Authorize]
[PatchCommand(Routes.Users.Item)]
public sealed record UserPatchCommand(
        [FromRoute] ApplicationUserId Id,
        [FromBody] UserPatchRequestDTO UserPatchRequest,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : IValidatable, IHasRequestPromises<UserPatchCommand>
{
    public static void Promises(RequestPromises<UserPatchCommand> it) => it
        .IsAbout<ApplicationUser>().SeenBy(Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins).OthersGet<UserErrors.NotFound>()
        .IsSentBy(Audience.Itself)
        .NotEnough(Audience.SystemAdmins, because: "a profile, its email above all, is its owner's alone")
        .Decides((user, request, caller) => user.Update(
            firstName: request.UserPatchRequest.FirstName.Or(user.FirstName).Trim(),
            lastName: request.UserPatchRequest.LastName.Or(user.LastName).Trim(),
            email: ApplicationUser.NormalizeEmail(request.UserPatchRequest.Email.Or(user.Email)),
            phoneNumber: request.UserPatchRequest.PhoneNumber.Or(user.PhoneNumber).Trim()));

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

        if (changeError is { } failed)
            return failed.PassOn<UserPatchOutcome>();

        return updated;
    }
}
