using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.ViewModels;

/// <summary>A user's membership of an organization: who they are, and how the organization reaches them.</summary>
public sealed partial record OrganizationMemberViewModel : IViewModel<OrganizationUser>
{
    public string Id { get; init; } = string.Empty;
    public string OrganizationId { get; init; } = string.Empty;
    public string UserId { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    [Example("ada@acme.example")]
    public string OrganizationEmail { get; init; } = string.Empty;
    [Example("+15550100200")]
    public string OrganizationPhone { get; init; } = string.Empty;
    [ValuesOf(typeof(OrganizationUserStatus))]
    public string Status { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }

    // Id, OrganizationId, UserId, the contact details and Status map by name. Mapped in memory, User must be loaded.
    Mapping<OrganizationUser, OrganizationMemberViewModel> Mapping => from => new()
    {
        FirstName = from.User.FirstName,
        LastName = from.User.LastName,
        CreatedAt = from.CreatedOn,
    };
}
