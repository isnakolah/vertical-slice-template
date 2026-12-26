using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.Organizations.ViewModels;

namespace VerticalSlice.Api.Features.Organizations.Commands;

using OrganizationUserCreateOutcome = Outcome<
    OrganizationMemberViewModel,
    OrganizationErrors.NotFound,
    RequestErrors.Forbidden,
    OrganizationErrors.RoleNotFound,
    OrganizationErrors.MemberDetailsTaken,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Add a member to an organization</summary>
/// <remarks>
/// Creates a user as a member of the organization, with the organization's own contact details for them and an optional role,
/// and returns the membership with the new user's URL in Location. The user and the membership start inactive: activate them
/// with <see cref="UserManagement.Commands.UserActivateCommand"/>. Needs an admin of the organization, or a system admin:
/// another member gets a <see cref="RequestErrors.Forbidden">403</see>. Another organization is a
/// <see cref="OrganizationErrors.NotFound">404</see>, as one that doesn't exist.
/// </remarks>
[Authorize]
[PasswordRateLimited]
[CreateCommand(Routes.Organizations.Members, location: Routes.Organizations.MemberUser)]
public sealed record OrganizationUserCreateCommand(
        [FromRoute] OrganizationId OrganizationId,
        [FromBody] OrganizationUserCreateDTO NewOrganizationUser
    ) : IHasRequestPromises<OrganizationUserCreateCommand>
{
    public static void Promises(RequestPromises<OrganizationUserCreateCommand> it) => it
        .IsAbout<Organization>()
            .SeenBy(Audience.ItsMembers | Audience.SystemAdmins)
            .OthersGet<OrganizationErrors.NotFound>()
        .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
        .Creates((organization, request, caller) =>
                 ApplicationUser.Create(
                    firstName: request.NewOrganizationUser.NewUser.FirstName.Trim(),
                    lastName: request.NewOrganizationUser.NewUser.LastName.Trim(),
                    email: request.NewOrganizationUser.NewUser.Email.Value.Trim(),
                    phoneNumber: request.NewOrganizationUser.NewUser.PhoneNumber.Value.Trim(),
                    passwordHash: "")
                )
            .AndLeaves<OrganizationUser>(
                which: (membership, user, request, caller) => membership.UserId == user.Id && membership.OrganizationId == request.OrganizationId,
                holds: membership => membership.Status == OrganizationUserStatus.Pending && !membership.IsAdmin)
            .Emails(user => user.Email);
}

public sealed class OrganizationUserCreateCommandHandler(
        IPasswordHasherService passwordHasher,
        IApplicationDbContext dbContext,
        ICurrentUserAccess access
    ) : IRequestHandler<OrganizationUserCreateCommand, OrganizationUserCreateOutcome>
{
    public async Task<OrganizationUserCreateOutcome> HandleAsync(OrganizationUserCreateCommand request, CancellationToken cancellationToken)
    {
        // An organization you're not a member of: the same 404 as one that doesn't exist.
        IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

        (Organization organization, OrganizationErrors.NotFound? error) = await visibleOrganizations
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.OrganizationId,
                onMissing: () => new OrganizationErrors.NotFound(request.OrganizationId),
                cancellationToken: cancellationToken);

        if (error is OrganizationErrors.NotFound)
            return error;

        RequestErrors.Forbidden? forbidden = await access.RequireAdminOfAsync(request.OrganizationId, cancellationToken);

        if (forbidden is RequestErrors.Forbidden)
            return forbidden;

        Rules clashes = new Rules();
        UserCreateRequestDTO newUser = request.NewOrganizationUser.NewUser;
        string email = ApplicationUser.NormalizeEmail(newUser.Email.Value);
        string phoneNumber = newUser.PhoneNumber.Value.Trim();

        var userTaken = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(existing => existing.NormalizedEmail == email || existing.PhoneNumber == phoneNumber)
            .Select(existing => new { Email = existing.NormalizedEmail == email, PhoneNumber = existing.PhoneNumber == phoneNumber })
            .ToListAsync(cancellationToken);

        if (userTaken.Any(existing => existing.Email)) clashes.Add("NewUser.Email", "Email is already in use.");
        if (userTaken.Any(existing => existing.PhoneNumber)) clashes.Add("NewUser.PhoneNumber", "Phone number is already in use.");

        string organizationEmail = request.NewOrganizationUser.OrganizationEmail.Trim().ToLower();
        string organizationPhone = request.NewOrganizationUser.OrganizationPhone;

        var memberTaken = await dbContext
            .GetQueryable<OrganizationUser>()
            .Where(existing => existing.OrganizationEmail.ToLower() == organizationEmail || existing.OrganizationPhone == organizationPhone)
            .Select(existing => new { Email = existing.OrganizationEmail.ToLower() == organizationEmail, Phone = existing.OrganizationPhone == organizationPhone })
            .ToListAsync(cancellationToken);

        if (memberTaken.Any(existing => existing.Email)) clashes.Add(nameof(OrganizationUserCreateDTO.OrganizationEmail), "Organization email is already in use.");
        if (memberTaken.Any(existing => existing.Phone)) clashes.Add(nameof(OrganizationUserCreateDTO.OrganizationPhone), "Organization phone is already in use.");

        if (!clashes.IsValid)
            return new OrganizationErrors.MemberDetailsTaken(clashes.Errors);

        ApplicationUser user = ApplicationUser.Create(
            firstName: request.NewOrganizationUser.NewUser.FirstName.Trim(),
            lastName: request.NewOrganizationUser.NewUser.LastName.Trim(),
            email: request.NewOrganizationUser.NewUser.Email.Value.Trim(),
            phoneNumber: request.NewOrganizationUser.NewUser.PhoneNumber.Value.Trim(),
            passwordHash: passwordHasher.HashPassword(request.NewOrganizationUser.NewUser.Password.Value.Trim())
        );

        if (request.NewOrganizationUser.RoleId is RoleId roleId)
        {
            (Role role, OrganizationErrors.RoleNotFound? roleError) = await dbContext
                .GetQueryable<Role>()
                .FirstOrErrorAsync(
                    predicate: existing => existing.Id == roleId && existing.OrganizationId == request.OrganizationId,
                    onMissing: () => new OrganizationErrors.RoleNotFound(roleId),
                    cancellationToken: cancellationToken);

            if (roleError is OrganizationErrors.RoleNotFound)
                return roleError;

            user.Roles.Add(UserRole.Create(role: role, user: user));
        }

        OrganizationUser newOrganizationUser = OrganizationUser.Create(
            user: user,
            organization: organization,
            organizationEmail: request.NewOrganizationUser.OrganizationEmail,
            organizationPhone: request.NewOrganizationUser.OrganizationPhone
        );

        dbContext.Add(newOrganizationUser);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                // Another request took one of these details between the checks above and this insert: the same 409.
                .Replace((PersistenceErrors.Duplicate duplicate) => new OrganizationErrors.MemberDetailsTaken(duplicate.FieldErrors))
                .PassOn<OrganizationUserCreateOutcome>();

        return newOrganizationUser.ToOrganizationMemberViewModel();
    }
}
