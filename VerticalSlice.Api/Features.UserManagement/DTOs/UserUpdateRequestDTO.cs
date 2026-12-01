namespace VerticalSlice.Api.Features.UserManagement.DTOs;

/// <summary>A profile update. Whether the email or phone number belongs to someone else is checked by the handler, as a 409.</summary>
public sealed record UserUpdateRequestDTO : IValidatable
{
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string PhoneNumber { get; init; } = string.Empty;
    public string ProfileImageUrl { get; init; } = string.Empty;

    public void Validate(Rules rules)
    {
        rules.For(FirstName).NotEmpty().MaxLength(50);
        rules.For(LastName).NotEmpty().MaxLength(50);
        rules.For(Email).NotEmpty().Email().MaxLength(100);
        rules.For(PhoneNumber).NotEmpty().MaxLength(15).PhoneNumber();
        rules.For(ProfileImageUrl).NotEmpty().Url();
    }
}
