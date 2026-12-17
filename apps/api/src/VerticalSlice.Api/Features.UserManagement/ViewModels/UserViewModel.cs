using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.ViewModels;

/// <summary>A user as clients see it. Its <see cref="Version"/> is sent as the <c>ETag</c> header, not in the body.</summary>
public sealed partial record UserViewModel : IViewModel<ApplicationUser>, IVersioned
{
    public string Id { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    /// <summary>Whether the address is confirmed: through a confirmation or reset link, or vouched for by a sign-in provider.</summary>
    public bool EmailVerified { get; init; }
    public string PhoneNumber { get; init; } = string.Empty;
    public bool Active { get; init; }
    [Example("Team lead")]
    public string Role { get; init; } = string.Empty;
    public string RoleId { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    /// <summary>When it last changed: when it was created, until its first change.</summary>
    public DateTime UpdatedAt { get; init; }

    [JsonIgnore]
    public long Version { get; init; }

    // The rest map by name. A user can hold several roles: these name the one assigned first, and are empty for a
    // user with none. Mapped in memory (From), the user's Roles and each one's Role must be loaded. See
    // UserViewModel.Mapping.cs. The role's ID is read as a number and encoded outside the subquery: SQL can't encode it.
    Mapping<ApplicationUser, UserViewModel> Mapping => from => new UserViewModel
    {
        Role = from.Roles
            .OrderBy(userRole => userRole.CreatedOn)
            .Select(userRole => userRole.Role.Name)
            .FirstOrDefault() ?? string.Empty,
        RoleId = StrongIds.Encode(from.Roles
            .OrderBy(userRole => userRole.CreatedOn)
            .Select(userRole => (Entities.RoleId?)userRole.RoleId)
            .FirstOrDefault()) ?? string.Empty,
        Active = from.IsActive,
        EmailVerified = from.IsEmailVerified,
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
    };
}
