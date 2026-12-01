namespace VerticalSlice.Api.Features.UserManagement.DTOs;

/// <summary>Whether the token is one this user was issued, and still live, is checked when it's redeemed.</summary>
public sealed record RefreshTokenRequestDTO : IValidatable
{
    public SensitiveString RefreshToken { get; set; }

    public void Validate(Rules rules) =>
        rules.For(RefreshToken).NotEmpty().MinLength(10);
}
