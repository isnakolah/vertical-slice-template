using System.ComponentModel.DataAnnotations;

namespace VerticalSlice.Api.Features.Auth.DTOs;

public sealed record LoginWithEmailPasswordRequestDTO
{
    [Required] public string Email { get; init; } = string.Empty;
    [Required] public SensitiveString Password { get; init; } = string.Empty;
}

public sealed class LoginRequestDTOValidator : AbstractValidator<LoginWithEmailPasswordRequestDTO>
{
    public LoginRequestDTOValidator()
    {
        RuleFor(dto => dto.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Email is required")
            .Matches(@"^.+@.+\..+$").WithMessage("Email '{PropertyValue}' is not a valid email address");

        RuleFor(dto => dto.Password)
            .Must(password => !string.IsNullOrEmpty(password.Value))
            .WithMessage("Password is required");
    }
}
