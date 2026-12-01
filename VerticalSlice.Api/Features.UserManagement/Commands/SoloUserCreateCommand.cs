using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Queries;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.UserManagement.Commands;

[AllowAnonymous]
[PasswordRateLimited]
[CreateCommand(
    route: Routes.Users.Register,
    summary: "Register a new user account",
    description: "Accepts a UserCreateRequestDTO, creates an ApplicationUser with its own Organization and SoloUser role, persists both entities, and returns the created user's ID, full name, email, and assigned role."
)]
public sealed record SoloUserCreateCommand(
        [FromBody] UserCreateRequestDTO UserCreateRequestDTO
    ) : ICreateHttpRequest<UserViewModel>;

public sealed class SoloUserCreateCommandHandler (
        IApplicationDbContext dbContext,
        IPasswordHasherService passwordHasher
    ) : ICreateHttpRequestHandler<SoloUserCreateCommand, UserViewModel>
{
    public async Task<CreatedAtRoute<ApiResponse<UserViewModel>>> HandleAsync(SoloUserCreateCommand request, CancellationToken cancellationToken)
    {
        var email = request.UserCreateRequestDTO.Email.Value.Trim();
        var phoneNumber = request.UserCreateRequestDTO.PhoneNumber.Value.Trim();

        // One query for both, and a 409 naming each one taken. The return type can't carry a 409, so it's thrown.
        var normalizedEmail = email.ToLower();
        var taken = await dbContext
            .GetQueryable<ApplicationUser>()
            .Where(existing => existing.Email.ToLower() == normalizedEmail || existing.PhoneNumber == phoneNumber)
            .Select(existing => new { Email = existing.Email.ToLower() == normalizedEmail, PhoneNumber = existing.PhoneNumber == phoneNumber })
            .ToListAsync(cancellationToken);

        var clashes = new Rules();
        if (taken.Any(existing => existing.Email))
            clashes.Add(nameof(UserCreateRequestDTO.Email), "Email is already in use.");
        if (taken.Any(existing => existing.PhoneNumber))
            clashes.Add(nameof(UserCreateRequestDTO.PhoneNumber), "Phone number is already in use.");
        if (!clashes.IsValid)
            throw new ConflictException(clashes.Errors);

        var user = ApplicationUser.Create(
            firstName: request.UserCreateRequestDTO.FirstName.Trim(),
            lastName: request.UserCreateRequestDTO.LastName.Trim(), 
            email: email, 
            phoneNumber: phoneNumber,
            passwordHash: passwordHasher.HashPassword(request.UserCreateRequestDTO.Password))
        ;

        user.Activate();

        var organization = Organization.Create(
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

        await dbContext.SaveChangesAsync(cancellationToken: cancellationToken);

        return ApiResult.CreatedAt<UserGetByIdQuery, UserViewModel>(
            id: user.Id,
            data: new UserViewModel
            {
                Id = user.Id,
                CreatedOn = user.CreatedOn,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email,
                Role = user.Roles.FirstOrDefault()?.Role.Name ?? string.Empty,
                RoleId = user.Roles.FirstOrDefault()?.Role.Id ?? default,
            }
        );
    }
}
