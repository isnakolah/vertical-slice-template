using VerticalSlice.Api.Features.Caching.Events;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using UserProfileChangeOutcome = Outcome<
    UserViewModel,
    UserErrors.DetailsTaken,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>
/// Saves a user's new profile, shared by PUT (every field sent) and PATCH (the fields sent, the rest kept). The email
/// and phone number must not belong to anyone else; a profile that's already as asked succeeds without a save.
/// </summary>
internal static class UserProfileChange
{
    public static async Task<UserProfileChangeOutcome> ApplyAsync(
        IApplicationDbContext dbContext,
        IEventPublisher publisher,
        ApplicationUser user,
        string firstName,
        string lastName,
        string email,
        string phoneNumber,
        CancellationToken cancellationToken)
    {
        firstName = firstName.Trim();
        lastName = lastName.Trim();
        email = email.Trim().ToLower();
        phoneNumber = phoneNumber.Trim();

        // Taken by someone else: the user's own email and phone number are theirs to keep.
        var taken = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(other => other.Id != user.Id && (other.Email.ToLower() == email || other.PhoneNumber == phoneNumber))
            .Select(other => new { Email = other.Email.ToLower() == email, PhoneNumber = other.PhoneNumber == phoneNumber })
            .ToListAsync(cancellationToken);

        Rules clashes = new Rules();
        if (taken.Any(other => other.Email))
            clashes.Add(nameof(DTOs.UserUpdateRequestDTO.Email), "Email is already in use.");
        if (taken.Any(other => other.PhoneNumber))
            clashes.Add(nameof(DTOs.UserUpdateRequestDTO.PhoneNumber), "Phone number is already in use.");
        if (!clashes.IsValid)
            return new UserErrors.DetailsTaken(clashes.Errors);

        bool unchanged = Same(user.FirstName, firstName) && Same(user.LastName, lastName)
            && Same(user.Email, email) && Same(user.PhoneNumber, phoneNumber);

        if (unchanged)
            return user.ToUserViewModel();

        user.Update(firstName: firstName, lastName: lastName, email: email, phoneNumber: phoneNumber);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                // Another request took the email between the check above and this save: the same 409.
                PersistenceErrors.Duplicate duplicate => new UserErrors.DetailsTaken(duplicate.FieldErrors),
                PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                PersistenceErrors.Changed changed => changed,
                PersistenceErrors.SaveFailed saveFailed => saveFailed,
            };

        await publisher.Publish(new InvalidateUserCacheEvent(user.Id), cancellationToken);

        return user.ToUserViewModel();
    }

    private static bool Same(string current, string requested) =>
        string.Equals(current.Trim(), requested, StringComparison.InvariantCultureIgnoreCase);
}
