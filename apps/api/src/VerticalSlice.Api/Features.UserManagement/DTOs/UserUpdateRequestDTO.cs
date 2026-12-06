namespace VerticalSlice.Api.Features.UserManagement.DTOs;

/// <summary>A profile replacement (PUT). Whether the email or phone number belongs to someone else is checked by the handler, as a 409.</summary>
public sealed record UserUpdateRequestDTO : IValidatable
{
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string PhoneNumber { get; init; } = string.Empty;
    [Example("https://app.example.com/people/ada.png")]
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

/// <summary>
/// The JSON Merge Patch body for a profile: only the members sent change. None of them can be cleared, so each one
/// sent must hold a valid value.
/// </summary>
public sealed record UserPatchRequestDTO : IValidatable
{
    public Optional<string> FirstName { get; init; }
    public Optional<string> LastName { get; init; }
    public Optional<string> Email { get; init; }
    public Optional<string> PhoneNumber { get; init; }

    public void Validate(Rules rules)
    {
        if (FirstName.IsSet)
            rules.For(FirstName.Value, path: nameof(FirstName)).NotEmpty().MaxLength(50);

        if (LastName.IsSet)
            rules.For(LastName.Value, path: nameof(LastName)).NotEmpty().MaxLength(50);

        if (Email.IsSet)
            rules.For(Email.Value, path: nameof(Email)).NotEmpty().Email().MaxLength(100);

        if (PhoneNumber.IsSet)
            rules.For(PhoneNumber.Value, path: nameof(PhoneNumber)).NotEmpty().MaxLength(15).PhoneNumber();
    }
}
