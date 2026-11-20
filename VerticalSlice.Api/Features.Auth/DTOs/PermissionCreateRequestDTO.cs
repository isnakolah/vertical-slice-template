using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

/// <summary>A new permission. Whether the name is taken is checked by the handler, as a 409.</summary>
public sealed record PermissionCreateRequestDto : IValidatable
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required RoleId? RoleId { get; init; }
    public required string[] PermissionTypes { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(Name).NotEmpty();
        rules.For(Description).NotEmpty();
        rules.For(PermissionTypes).NotEmpty();
        rules.ForEach(PermissionTypes, type => type.Check(Enum.TryParse<PermissionType>(type.Value, ignoreCase: true, out _), "must be a valid permission type"));
    }
}
