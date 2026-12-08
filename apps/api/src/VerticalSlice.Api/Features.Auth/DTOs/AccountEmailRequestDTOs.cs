namespace VerticalSlice.Api.Features.Auth.DTOs;

/// <summary>A token from an account email. Whether it's one this server sent, and still open, is checked when it's redeemed.</summary>
public sealed record EmailTokenRequestDTO : IValidatable
{
    [Example("Zm9vYmFyYmF6cXV4cXV1eGNvcmdlZ3JhdWx0Z2FycGx5")]
    public SensitiveString Token { get; init; } = string.Empty;

    public void Validate(Rules rules) =>
        rules.For(Token).NotEmpty();
}

/// <summary>The address to send an account email to. Answered the same whether or not an account has it.</summary>
public sealed record EmailAddressRequestDTO : IValidatable
{
    [Example("ada@example.com")]
    public SensitiveString Email { get; init; } = string.Empty;

    public void Validate(Rules rules) =>
        rules.For(Email).NotEmpty().Email();
}

/// <summary>A password reset: the token from the email, and the new password, held to the rules a new account's is.</summary>
public sealed record PasswordResetRequestDTO : IValidatable
{
    [Example("Zm9vYmFyYmF6cXV4cXV1eGNvcmdlZ3JhdWx0Z2FycGx5")]
    public SensitiveString Token { get; init; } = string.Empty;

    [Example("Correct-Horse-7")]
    public SensitiveString NewPassword { get; init; } = string.Empty;

    public void Validate(Rules rules)
    {
        rules.For(Token).NotEmpty();
        rules.For(NewPassword).Password();
    }
}
