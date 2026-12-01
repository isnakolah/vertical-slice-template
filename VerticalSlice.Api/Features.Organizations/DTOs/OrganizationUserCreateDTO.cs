using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Features.Organizations.DTOs;

/// <summary>
/// A user to add to an organization. <see cref="NewUser"/> is checked by its own rules. Whether either email or
/// phone number is taken is checked by the handler, as a 409.
/// </summary>
public sealed partial record OrganizationUserCreateDTO : IValidatable
{
    [Required] public required string OrganizationEmail { get; init; }
    [Required] public required string RoleId { get; init; }
    [Required] public required string OrganizationPhone { get; init; }
    [Required] public required UserCreateRequestDTO NewUser { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(OrganizationEmail).NotEmpty().Email();
        rules.For(OrganizationPhone).NotEmpty().Matches(OrganizationPhonePattern(), "must be a valid phone number");
    }

    [GeneratedRegex(@"^\+?\d{7,15}$")]
    private static partial Regex OrganizationPhonePattern();
}
