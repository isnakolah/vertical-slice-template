using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Queries;
using Microsoft.AspNetCore.Mvc;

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
    ) : ICreateHttpRequest<UserGetDTO>;

public sealed class SoloUserCreateCommandHandler (
        IApplicationDbContext dbContext,
        IPasswordHasherService passwordHasher
    ) : ICreateHttpRequestHandler<SoloUserCreateCommand, UserGetDTO>
{
    public async Task<CreatedAtRoute<ApiResponse<UserGetDTO>>> Handle(SoloUserCreateCommand request, CancellationToken cancellationToken)
    {
        var user = ApplicationUser.Create(
            firstName: request.UserCreateRequestDTO.FirstName.Trim(),
            lastName: request.UserCreateRequestDTO.LastName.Trim(), 
            email: request.UserCreateRequestDTO.Email.Value.Trim(), 
            phoneNumber: request.UserCreateRequestDTO.PhoneNumber.Value.Trim(),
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

        return ApiResult.CreatedAt<UserGetByIdQuery, UserGetDTO>(
            id: user.ID,
            data: new UserGetDTO
            {
                ID = user.ID,
                CreatedOn = user.CreatedOn,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email,
                Role = user.Roles.FirstOrDefault()?.Role.Name ?? string.Empty,
                RoleID = user.Roles.FirstOrDefault()?.Role.ID ?? default,
            }
        );
    }
}

public sealed class UserCreateCommandValidator 
    : AbstractValidator<SoloUserCreateCommand>
{
    public UserCreateCommandValidator(IApplicationDbContext dbContext)
    {
        RuleFor(command => command.UserCreateRequestDTO)
            .SetValidator(new UserCreateRequestDTOValidator(dbContext));
    }
}
