using System.ComponentModel.DataAnnotations;
using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

/// <summary>A new role. Whether the organization already has one by that name is checked by the handler, as a 409.</summary>
public sealed record RoleCreateDTO : IValidatable
{
    [Example("Team lead")]
    [Required] public required string Name { get; init; }
    [Required] public required string Description { get; init; }

    /// <summary>The organization the role is for. Optional: without it, the one you're signed in to.</summary>
    public OrganizationId? OrganizationId { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(Name).NotEmpty();
        rules.For(Description).NotEmpty();
    }
}
