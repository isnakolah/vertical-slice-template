using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Organizations.Commands;

[Authorize]
[PasswordRateLimited]
[CreateCommand(
    route: Routes.Organizations.CreateUser,
    summary: "Add a user to an organization",
    description: "Creates an association between the specified user and organization, including organization contact details."
)]
public sealed record OrganizationUserCreateCommand(
        [FromRoute] OrganizationId OrganizationId,
        [FromBody] OrganizationUserCreateDto NewOrganizationUser
    ) : IHttpRequest;

public sealed class OrganizationUserCreateCommandHandler(
        IPasswordHasherService passwordHasher,
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser
    ) : IHttpRequestHandler<OrganizationUserCreateCommand>
{
    public async Task<IResult> Handle(OrganizationUserCreateCommand request, CancellationToken cancellationToken)
    {
        var organization = await dbContext
            .GetQueryable<Organization>()
            .Where(organization => dbContext
                .GetQueryable<OrganizationUser>()
                .Any(member =>
                    member.OrganizationId == organization.Id
                    && member.UserId == currentUser.UserId
                    && member.Status == OrganizationUserStatus.Active
                    && !member.IsDeleted))
            .FirstOrDefaultAsync(organization => organization.Id == request.OrganizationId, cancellationToken);

        // The same response as an organization that doesn't exist, so outsiders can't tell which IDs are real.
        if (organization is null)
            throw new EntityNotFoundException(typeof(Organization), request.OrganizationId);

        var clashes = new Rules();
        var newUser = request.NewOrganizationUser.NewUser;
        var email = newUser.Email.Value.Trim().ToLower();
        var phoneNumber = newUser.PhoneNumber.Value.Trim();

        var userTaken = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(existing => existing.Email.ToLower() == email || existing.PhoneNumber == phoneNumber)
            .Select(existing => new { Email = existing.Email.ToLower() == email, PhoneNumber = existing.PhoneNumber == phoneNumber })
            .ToListAsync(cancellationToken);

        if (userTaken.Any(existing => existing.Email)) clashes.Add("NewUser.Email", "Email is already in use.");
        if (userTaken.Any(existing => existing.PhoneNumber)) clashes.Add("NewUser.PhoneNumber", "Phone number is already in use.");

        var organizationEmail = request.NewOrganizationUser.OrganizationEmail.Trim().ToLower();
        var organizationPhone = request.NewOrganizationUser.OrganizationPhone;

        var memberTaken = await dbContext
            .GetQueryable<OrganizationUser>()
            .Where(existing => existing.OrganizationEmail.ToLower() == organizationEmail || existing.OrganizationPhone == organizationPhone)
            .Select(existing => new { Email = existing.OrganizationEmail.ToLower() == organizationEmail, Phone = existing.OrganizationPhone == organizationPhone })
            .ToListAsync(cancellationToken);

        if (memberTaken.Any(existing => existing.Email)) clashes.Add(nameof(OrganizationUserCreateDto.OrganizationEmail), "Organization email is already in use.");
        if (memberTaken.Any(existing => existing.Phone)) clashes.Add(nameof(OrganizationUserCreateDto.OrganizationPhone), "Organization phone is already in use.");

        if (!clashes.IsValid) return ApiResult.Conflict<object>(clashes.Errors);

        var user = ApplicationUser.Create(
            firstName: request.NewOrganizationUser.NewUser.FirstName.Trim(),
            lastName: request.NewOrganizationUser.NewUser.LastName.Trim(),
            email: request.NewOrganizationUser.NewUser.Email.Value.Trim(),
            phoneNumber: request.NewOrganizationUser.NewUser.PhoneNumber.Value.Trim(),
            passwordHash: passwordHasher.HashPassword(request.NewOrganizationUser.NewUser.Password.Value.Trim())
        );

        var newOrganizationUser = OrganizationUser.Create(
            user: user,
            organization: organization,
            organizationEmail: request.NewOrganizationUser.OrganizationEmail,
            organizationPhone: request.NewOrganizationUser.OrganizationPhone
        );

        dbContext.Add(newOrganizationUser);

        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok();
    }
}
