using System.ComponentModel.DataAnnotations;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Organizations.DTOs;

public sealed record OrganizationUserCreateDto
{
    [Required] public required string OrganizationEmail { get; init; }
    [Required] public required string RoleId { get; init; }
    [Required] public required string OrganizationPhone { get; init; }
    [Required] public required UserCreateRequestDto NewUser { get; init; }
}

public sealed class OrganizationUserCreateDtoValidator : AbstractValidator<OrganizationUserCreateDto>
{
    public OrganizationUserCreateDtoValidator(IApplicationDbContext dbContext)
    {
        RuleFor(dto => dto.OrganizationEmail)
            .NotEmpty().WithMessage("Organization email is required")
            .EmailAddress().WithMessage("A valid email address is required")
            .MustAsync(async (email, cancellationToken) =>
                !await dbContext
                    .GetQueryable<OrganizationUser>()
                    .AnyAsync(orgUser => orgUser.OrganizationEmail.ToLower().Trim() == email.ToLower().Trim(), cancellationToken))
            .WithMessage("Email '{PropertyValue}' is already in use");

        RuleFor(dto => dto.OrganizationPhone)
            .NotEmpty().WithMessage("Organization phone is required")
            .Matches(@"^\+?\d{7,15}$").WithMessage("A valid phone number is required")
            .MustAsync(async (phone, cancellationToken) =>
                !await dbContext
                    .GetQueryable<OrganizationUser>()
                    .AnyAsync(orgUser => orgUser.OrganizationPhone == phone, cancellationToken))
            .WithMessage("Phone '{PropertyValue}' is already in use");

        RuleFor(dto => dto.NewUser)
            .SetValidator(new UserCreateRequestDtoValidator(dbContext));
    }
}
