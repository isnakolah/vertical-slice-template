using System.ComponentModel.DataAnnotations;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

/// <summary>A new role. Whether the organization already has one by that name is checked by the handler, as a 409.</summary>
public sealed record RoleCreateDTO : IValidatable
{
    [Required] public required string Name { get; init; }
    [Required] public required string Description { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(Name).NotEmpty();
        rules.For(Description).NotEmpty();
    }
}
