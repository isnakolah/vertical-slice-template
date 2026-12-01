using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.ViewModels;

public record UserViewModel : IViewModel<ApplicationUser>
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

    public void Mapping(Profile profile)
    {
        profile.CreateMap<ApplicationUser, UserViewModel>();
    }
}
