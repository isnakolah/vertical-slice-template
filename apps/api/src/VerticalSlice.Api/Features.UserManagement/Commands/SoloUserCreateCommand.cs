using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Features.UserManagement.Commands;

using SoloUserCreateOutcome = Outcome<
    UserViewModel,
    UserErrors.DetailsTaken,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Register a new user account</summary>
/// <remarks>
/// Creates an active user with their own organization and SoloUser role, and returns the user with its URL in Location. A 409
/// <see cref="UserErrors.DetailsTaken"/> names each of the email and phone number already in use: an accepted, rate-limited
/// account-enumeration risk (see README).
/// </remarks>
[AllowAnonymous]
[PasswordRateLimited]
[CreateCommand(Routes.Auth.Register, location: Routes.Users.Item)]
public sealed record SoloUserCreateCommand(
        [FromBody] UserCreateRequestDTO UserCreateRequestDTO
    ) : INotReplayableRequest, IHasRequestPromises<SoloUserCreateCommand>
{
    public static void Promises(RequestPromises<SoloUserCreateCommand> it) => it
        .IsSentBy(Audience.Anyone)
        .Creates((request, caller) =>
        {
            ApplicationUser user = ApplicationUser.Create(
                firstName: request.UserCreateRequestDTO.FirstName.Trim(),
                lastName: request.UserCreateRequestDTO.LastName.Trim(),
                email: request.UserCreateRequestDTO.Email.Value.Trim(),
                phoneNumber: request.UserCreateRequestDTO.PhoneNumber.Value.Trim(),
                passwordHash: "");

            user.Activate();
            return user;
        })
            .AndLeaves<OrganizationUser>(
                which: (membership, user, request, caller) => membership.UserId == user.Id,
                holds: membership => membership.IsAdmin && membership.Status == OrganizationUserStatus.Active)
            .AndLeaves<UserRole>(
                which: (role, user, request, caller) => role.ApplicationUserId == user.Id,
                holds: role => role.Role.Name == "SoloUser")
            .AlsoChanges<Organization>(because: "the user is the admin of an organization of their own")
            .AlsoChanges<Role>(because: "the user's SoloUser role belongs to their own organization")
            .Emails(user => user.Email);
}

public sealed class SoloUserCreateCommandHandler(
        IApplicationDbContext dbContext,
        IPasswordHasherService passwordHasher
    ) : IRequestHandler<SoloUserCreateCommand, SoloUserCreateOutcome>
{
    public async Task<SoloUserCreateOutcome> HandleAsync(SoloUserCreateCommand request, CancellationToken cancellationToken)
    {
        string email = request.UserCreateRequestDTO.Email.Value.Trim();
        string phoneNumber = request.UserCreateRequestDTO.PhoneNumber.Value.Trim();

        // One query for both, and a 409 naming each one taken.
        string normalizedEmail = ApplicationUser.NormalizeEmail(email);
        var taken = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(existing => existing.NormalizedEmail == normalizedEmail || existing.PhoneNumber == phoneNumber)
            .Select(existing => new { Email = existing.NormalizedEmail == normalizedEmail, PhoneNumber = existing.PhoneNumber == phoneNumber })
            .ToListAsync(cancellationToken);

        Rules clashes = new Rules();
        
        if (taken.Any(existing => existing.Email))
            clashes.Add(nameof(UserCreateRequestDTO.Email), "Email is already in use.");
        if (taken.Any(existing => existing.PhoneNumber))
            clashes.Add(nameof(UserCreateRequestDTO.PhoneNumber), "Phone number is already in use.");
        if (!clashes.IsValid)
            return new UserErrors.DetailsTaken(clashes.Errors);

        ApplicationUser user = ApplicationUser.Create(
            firstName: request.UserCreateRequestDTO.FirstName.Trim(),
            lastName: request.UserCreateRequestDTO.LastName.Trim(),
            email: email,
            phoneNumber: phoneNumber,
            passwordHash: passwordHasher.HashPassword(request.UserCreateRequestDTO.Password));

        user.Activate();

        Organization organization = Organization.Create(
            name: user.FullName,
            slug: $"{user.FirstName.ToLowerInvariant()}-{user.LastName.ToLowerInvariant()}-{Guid.NewGuid().ToString("N")[..8]}",
            description: null,
            status: OrganizationStatus.Active, 
            websiteUrl: null,
            contactEmail: user.Email,
            contactPhone: user.PhoneNumber
        );
        
        user.Roles.Add(
            UserRole.Create(
                role: Role.Create(
                    name: "SoloUser",
                    description: "Solo User",
                    organization: organization),
                user: user
            )
        );

        organization.AddAdminUser(
            user: user,
            organizationEmail: user.Email,
            organizationPhone: user.PhoneNumber
        );

        dbContext.Add(user);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                // Another request took the email between the check above and this insert: the same 409.
                .Replace((PersistenceErrors.Duplicate duplicate) => new UserErrors.DetailsTaken(duplicate.FieldErrors))
                .PassOn<SoloUserCreateOutcome>();

        return user.ToUserViewModel();
    }
}
