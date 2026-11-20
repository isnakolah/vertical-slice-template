namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record  RefreshTokenRequestDto
{
    public SensitiveString RefreshToken { get; set; }
}

public sealed class RefreshTokenRequestDtoValidator : AbstractValidator<RefreshTokenRequestDto>
{
    public RefreshTokenRequestDtoValidator()
    {
        RuleFor(dto => dto.RefreshToken)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Refresh token is required")
            .Must(BeValidRefreshToken).WithMessage("Invalid refresh token format");
    }

    private static bool BeValidRefreshToken(SensitiveString token)
    {
        // Implement your validation logic here, e.g., check length or format
        return !string.IsNullOrWhiteSpace(token.Value) && token.Value.Length >= 10; // Example condition
    }
}