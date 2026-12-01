using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Auth.ViewModels;

public sealed record PermissionViewModel : IViewModel<Permission>
{
    public PermissionId Id { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public DateTime? DeletedAt { get; init; }
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public bool IsActive { get; init; }
    public string RoleId { get; init; } = "";
    public IEnumerable<string> Types { get; init; } = [];

    public void Mapping(Profile profile)
    {
        profile.CreateMap<Permission, PermissionViewModel>();

    }
}