namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record  RefreshTokenRequestDTO
{
    public SensitiveString RefreshToken { get; set; }
}

public sealed class RefreshTokenRequestDTOValidator : AbstractValidator<RefreshTokenRequestDTO>
{
    public RefreshTokenRequestDTOValidator()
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