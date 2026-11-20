using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

/// <summary>A new user. Whether the email or phone number is taken is checked by the handler that creates the user, as a 409.</summary>
public sealed record UserCreateRequestDto : IValidatable
{
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public SensitiveString Email { get; init; } = string.Empty;
    public SensitiveString Password { get; init; } = string.Empty;
    public SensitiveString PhoneNumber { get; init; } = string.Empty;
    public RoleId? RoleId { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(FirstName).NotEmpty().MaxLength(50);
        rules.For(LastName).NotEmpty().MaxLength(50);
        rules.For(Email).NotEmpty().Email();
        rules.For(PhoneNumber).NotEmpty().MaxLength(15).PhoneNumber();
        rules.For(Password).Password();
    }
}
