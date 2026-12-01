using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.ViewModels;

public sealed partial record UserViewModel : IViewModel<ApplicationUser>
{
    public string Id { get; init; } = string.Empty;
    public DateTime CreatedOn { get; init; }
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string PhoneNumber { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public string Role { get; init; } = string.Empty;
    public string RoleId { get; init; } = string.Empty;

    // The rest map by name. A user can hold several roles: these name the one assigned first, and are empty for a
    // user with none. Mapped in memory (From), the user's Roles and each one's Role must be loaded. See
    // UserViewModel.Mapping.cs.
    Mapping<ApplicationUser, UserViewModel> Mapping => from => new()
    {
        Role = from.Roles.OrderBy(userRole => userRole.CreatedOn).Select(userRole => userRole.Role.Name).FirstOrDefault() ?? string.Empty,
        RoleId = from.Roles.OrderBy(userRole => userRole.CreatedOn).Select(userRole => (string?)userRole.RoleId).FirstOrDefault() ?? string.Empty,
    };
}
