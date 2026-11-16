using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record UserCreateRequestDTO
{
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public SensitiveString Email { get; init; } = string.Empty;
    public SensitiveString Password { get; init; } = string.Empty;
    public SensitiveString PhoneNumber { get; init; } = string.Empty;
    public RoleID? RoleId { get; init; }
} 

public sealed class UserCreateRequestDTOValidator
    : AbstractValidator<UserCreateRequestDTO>
{
    public UserCreateRequestDTOValidator(IApplicationDbContext dbContext)
    {
        RuleFor(dto => dto.FirstName)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("First name cannot be empty")
            .MaximumLength(50).WithMessage("First name cannot exceed 50 characters");

        RuleFor(dto => dto.LastName)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Last name cannot be empty")
            .MaximumLength(50).WithMessage("Last name cannot exceed 50 characters");

        RuleFor(dto => dto.Email.Value)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Email cannot be empty")
            .Matches(@"^.+@.+\..+$").WithMessage("Email '{PropertyValue}' is not a valid email address")
            .MustAsync(IsEmailUniqueAsync).WithMessage("Email is already in use");

        RuleFor(dto => dto.PhoneNumber.Value)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Phone number cannot be empty")
            .MaximumLength(15).WithMessage("Phone number cannot exceed 15 characters")
            .Matches(@"^\+?[1-9]\d{1,14}$").WithMessage("Invalid phone number format")
            .MustAsync(async (phoneNumber, cancellationToken) =>
            {
                return !await dbContext.GetQueryable<ApplicationUser>()
                    .AnyAsync(user => user.PhoneNumber == phoneNumber.Trim(), cancellationToken);
            }).WithMessage("Phone number is already in use");

        RuleFor(dto => dto.Password.Value)
            .NotEmpty().WithMessage("Password cannot be empty")
            .MinimumLength(8).WithMessage("Password must be at least 8 characters")
            .MaximumLength(100).WithMessage("Password must be between 8 and 100 characters")
            .Matches("[A-Z]").WithMessage("Password must be at least one upper case letter")
            .Matches("[a-z]").WithMessage("Password must be at least one lower case letter")
            .Matches("[0-9]").WithMessage("Password must be at least one number")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain at least one special character");

        // RuleFor(x => x.RoleId)
        //     .NotEmpty().WithMessage("Role cannot be empty.");

        #region Local Functions

        return;
        
        async Task<bool> IsEmailUniqueAsync(string email, CancellationToken cancellationToken)
        {
            var emailExists = await dbContext.GetQueryable<ApplicationUser>()
                .AnyAsync(user => user.Email.ToLower() == email.Trim().ToLower(), cancellationToken);

            return !emailExists;
        }

        #endregion
    }
}
