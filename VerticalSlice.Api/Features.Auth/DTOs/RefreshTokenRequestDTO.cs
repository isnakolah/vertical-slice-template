namespace VerticalSlice.Api.Features.UserManagement.DTOs;

/// <summary>Whether the token is one this server issued, and still live, is checked when it's redeemed. A malformed one is that 401 too, not a 400.</summary>
public sealed record RefreshTokenRequestDTO : IValidatable
{
    [Example("q0Vx7mZ3bT9fK2sLw8pRj6Nd")]
    public SensitiveString RefreshToken { get; set; }

    public void Validate(Rules rules) =>
        rules.For(RefreshToken).NotEmpty();
}
