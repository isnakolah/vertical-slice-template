using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations.Entities;

[StrongId] public readonly partial record struct OrganizationUserID;

public sealed record OrganizationUser : IAuditableEntity<OrganizationUserID>
{
    #region AuditTrail

    public OrganizationUserID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public OrganizationUserStatus Status { get; set; }

    public required string OrganizationEmail { get; init; }
    public required string OrganizationPhone { get; init; }
    
    public OrganizationID OrganizationID { get; private init; }
    public required Organization Organization { get; init; }

    public ApplicationUserID UserID { get; private init; }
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
    
}
