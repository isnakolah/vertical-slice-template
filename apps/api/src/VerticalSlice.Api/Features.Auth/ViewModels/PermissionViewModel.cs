using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Auth.ViewModels;

/// <summary>A permission as clients see it. Its <see cref="Version"/> is sent as the <c>ETag</c> header, not in the body.</summary>
public sealed partial record PermissionViewModel : IViewModel<Permission>, IVersioned
{
    public PermissionId Id { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>When it last changed: when it was created, until its first change.</summary>
    public DateTime UpdatedAt { get; init; }
    [Example("Export reports")]
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public bool Active { get; init; }

    /// <summary>The role the permission was created for, when it was; a permission can belong to many roles.</summary>
    [MapIgnore]
    public string RoleId { get; init; } = "";

    /// <summary>Permission types aren't stored yet, so this is always empty.</summary>
    [MapIgnore]
    [Example(new string[0])]
    public IEnumerable<string> Types { get; init; } = [];

    [JsonIgnore]
    public long Version { get; init; }

    // Name and Description map by name. See PermissionViewModel.Mapping.cs.
    Mapping<Permission, PermissionViewModel> Mapping => from => new()
    {
        Active = from.IsActive,
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
    };
}
