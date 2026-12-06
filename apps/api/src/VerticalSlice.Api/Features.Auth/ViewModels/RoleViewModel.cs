using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Auth.ViewModels;

/// <summary>A role as clients see it. Its <see cref="Version"/> is sent as the <c>ETag</c> header, not in the body.</summary>
public sealed partial record RoleViewModel : IViewModel<Role>, IVersioned
{
    public RoleId Id { get; init; }
    [Example("Team lead")]
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public bool Active { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>When it last changed: when it was created, until its first change.</summary>
    public DateTime UpdatedAt { get; init; }

    [JsonIgnore]
    public long Version { get; init; }

    // Name and Description map by name. See RoleViewModel.Mapping.cs.
    Mapping<Role, RoleViewModel> Mapping => from => new()
    {
        Active = from.IsActive,
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
    };
}
