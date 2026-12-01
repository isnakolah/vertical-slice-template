using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Commands;

using SoloUserUpdateOutcome = Outcome<
    ApiResponse<UserViewModel>,
    UserErrors.NotFound,
    UserErrors.DetailsTaken,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

[Authorize]
[UpdateCommand(
    route: Routes.Users.Update,
    summary: "Solo User Update",
    description: "Updates the specified user's profile information"
)]
public sealed record SoloUserUpdateCommand(
        [FromRoute] ApplicationUserId Id,
        [FromBody] UserUpdateRequestDTO UserUpdateRequest
    ) : IValidatable
{
    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

public sealed class SoloUserUpdateCommandHandler(
        IApplicationDbContext dbContext,
        IEventPublisher publisher
    ) : IRequestHandler<SoloUserUpdateCommand, SoloUserUpdateOutcome>
{
    // The success value is the whole ApiResponse, not just the view model, so the no-change answer keeps its own message.
    public async Task<SoloUserUpdateOutcome> HandleAsync(SoloUserUpdateCommand request, CancellationToken cancellationToken)
    {
        (ApplicationUser user, UserErrors.NotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            // Its roles, for the response's Role and RoleId.
            .Include(user => user.Roles)
                .ThenInclude(userRole => userRole.Role)
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new UserErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is UserErrors.NotFound)
            return error;

        // Taken by someone else: the user's own email and phone number are theirs to keep.
        string email = request.UserUpdateRequest.Email.Trim().ToLower();
        string phoneNumber = request.UserUpdateRequest.PhoneNumber.Trim();

        var taken = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(other => other.Id != request.Id && (other.Email.ToLower() == email || other.PhoneNumber == phoneNumber))
            .Select(other => new { Email = other.Email.ToLower() == email, PhoneNumber = other.PhoneNumber == phoneNumber })
            .ToListAsync(cancellationToken);

        Rules clashes = new Rules();
        if (taken.Any(other => other.Email))
            clashes.Add(nameof(UserUpdateRequestDTO.Email), "Email is already in use.");
        if (taken.Any(other => other.PhoneNumber))
            clashes.Add(nameof(UserUpdateRequestDTO.PhoneNumber), "Phone number is already in use.");
        if (!clashes.IsValid)
            return new UserErrors.DetailsTaken(clashes.Errors);

        if (PropertiesAreStillTheSame(request, user))
            return ApiResult.Ok(user.ToUserViewModel(), "User profile is already up to date");

        user.Update(
            firstName: request.UserUpdateRequest.FirstName.Trim(),
            lastName: request.UserUpdateRequest.LastName.Trim(),
            email: email,
            phoneNumber: phoneNumber
        );

        dbContext.Update(user);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                // Another request took the email between the check above and this save: the same 409.
                PersistenceErrors.Duplicate duplicate => new UserErrors.DetailsTaken(duplicate.FieldErrors),
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                // Users have no concurrency token, so a change since the read means the user was deleted.
                PersistenceErrors.Changed => new UserErrors.NotFound(request.Id),
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        await publisher.Publish(new InvalidateUserCacheEvent(user.Id), cancellationToken);

        return ApiResult.Ok(user.ToUserViewModel());
    }
    private static bool PropertiesAreStillTheSame(SoloUserUpdateCommand request, ApplicationUser user)
    {
        return 
            string.Equals(user.FirstName.Trim(), request.UserUpdateRequest.FirstName.Trim(), StringComparison.InvariantCultureIgnoreCase)
            && string.Equals(user.LastName.Trim(), request.UserUpdateRequest.LastName.Trim(), StringComparison.InvariantCultureIgnoreCase)
            && string.Equals(user.Email.Trim(), request.UserUpdateRequest.Email.Trim(), StringComparison.InvariantCultureIgnoreCase)
            && string.Equals(user.PhoneNumber.Trim(), request.UserUpdateRequest.PhoneNumber.Trim(), StringComparison.InvariantCultureIgnoreCase);
    }
}
