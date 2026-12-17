using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using SoloUserUpdateOutcome = Outcome<
    UserViewModel,
    UserErrors.NotFound,
    RequestErrors.Forbidden,
    UserErrors.DetailsTaken,
    RequestErrors.PreconditionFailed,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Replace your profile</summary>
/// <remarks>
/// Replaces your first name, last name, email and phone number, and returns the user. Only you can change your profile:
/// someone you can see is a <see cref="RequestErrors.Forbidden">403</see>, anyone else a
/// <see cref="UserErrors.NotFound">404</see>. A <see cref="UserErrors.DetailsTaken">409</see> names each of the email and
/// phone number that belongs to someone else. Send the user's ETag in <paramref name="IfMatch"/> to update only the version
/// you read.
/// </remarks>
[Authorize]
[UpdateCommand(Routes.Users.Item)]
public sealed record SoloUserUpdateCommand(
        [FromRoute] ApplicationUserId Id,
        [FromBody] UserUpdateRequestDTO UserUpdateRequest,
        [FromHeader(Name = "If-Match")] string? IfMatch = null
    ) : IValidatable, IHasRequestPromises<SoloUserUpdateCommand>
{
    // A profile, its email above all, is its owner's alone: not even a system admin may change someone else's.
    public static void Promises(RequestPromises<SoloUserUpdateCommand> promises) => promises
        .About<ApplicationUser, UserErrors.NotFound>(seenBy: Audience.Itself | Audience.ItsMembers | Audience.SystemAdmins)
        .Allows(Audience.Itself)
        .Decides((user, request, caller) => user.Update(
            firstName: request.UserUpdateRequest.FirstName.Trim(),
            lastName: request.UserUpdateRequest.LastName.Trim(),
            email: ApplicationUser.NormalizeEmail(request.UserUpdateRequest.Email),
            phoneNumber: request.UserUpdateRequest.PhoneNumber.Trim()));

    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

public sealed class SoloUserUpdateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access,
        ICurrentUserService currentUser,
        IEventPublisher publisher
    ) : IRequestHandler<SoloUserUpdateCommand, SoloUserUpdateOutcome>
{
    public async Task<SoloUserUpdateOutcome> HandleAsync(SoloUserUpdateCommand request, CancellationToken cancellationToken)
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
            firstName: request.UserUpdateRequest.FirstName,
            lastName: request.UserUpdateRequest.LastName,
            email: request.UserUpdateRequest.Email,
            phoneNumber: request.UserUpdateRequest.PhoneNumber,
            cancellationToken: cancellationToken);

        if (changeError is { } failed)
            return failed.PassOn<SoloUserUpdateOutcome>();

        return updated;
    }
}
