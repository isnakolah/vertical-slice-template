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
        [FromBody] OrganizationUserCreateDTO NewOrganizationUser
    ) : IHttpRequest;

public sealed class OrganizationUserCreateCommandHandler(
        IPasswordHasherService passwordHasher,
        IApplicationDbContext dbContext
    ) : IHttpRequestHandler<OrganizationUserCreateCommand>
{
    public async Task<IResult> HandleAsync(OrganizationUserCreateCommand request, CancellationToken cancellationToken)
    {
        // The tenant filter hides organizations you're not a member of: the same 404 as one that doesn't exist.
        var organization = await dbContext
            .GetQueryable<Organization>()
            .FirstOrDefaultAsync(organization => organization.Id == request.OrganizationId, cancellationToken);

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

        if (memberTaken.Any(existing => existing.Email)) clashes.Add(nameof(OrganizationUserCreateDTO.OrganizationEmail), "Organization email is already in use.");
        if (memberTaken.Any(existing => existing.Phone)) clashes.Add(nameof(OrganizationUserCreateDTO.OrganizationPhone), "Organization phone is already in use.");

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
