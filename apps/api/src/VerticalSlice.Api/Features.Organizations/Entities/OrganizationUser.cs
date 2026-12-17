using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations.Entities;

[StrongId] public readonly partial record struct OrganizationUserId;

public sealed partial class OrganizationUser : IAuditableEntity<OrganizationUserId>
{
    #region AuditTrail

    public OrganizationUserId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public OrganizationUserStatus Status { get; set; }

    /// <summary>Whether they manage the organization's members and features. See <see cref="ICurrentUserAccess"/>.</summary>
    public bool IsAdmin { get; set; }

    public required string OrganizationEmail { get; init; }
    public required string OrganizationPhone { get; init; }
    
    public OrganizationId OrganizationId { get; private init; }
    public required Organization Organization { get; init; }

    public ApplicationUserId UserId { get; private init; }
    public required ApplicationUser User { get; init; }

    public static OrganizationUser Create(ApplicationUser user, Organization organization, string organizationEmail, string organizationPhone)
    {
        return new OrganizationUser
        {
            User = user,
            Organization = organization,
            OrganizationEmail = organizationEmail,
            OrganizationPhone = organizationPhone
        };
    }

    public void Activate() => Status = OrganizationUserStatus.Active;
}
