using System.ComponentModel.DataAnnotations;

namespace VerticalSlice.Api.Features.Auth.DTOs;

public sealed record LoginWithEmailPasswordRequestDTO : IValidatable
{
    [Required] public string Email { get; init; } = string.Empty;
    [Required] public SensitiveString Password { get; init; } = string.Empty;

    public void Validate(Rules rules)
    {
        rules.For(Email).NotEmpty().Email();
        rules.For(Password).NotEmpty();
    }
}
