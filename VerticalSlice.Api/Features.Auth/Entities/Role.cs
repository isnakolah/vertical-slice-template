using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct RoleID;

public sealed record Role : IAuditableEntity<RoleID>
{
    private Role()
    {
    }

    #region AuditTrail

    public RoleID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool IsActive { get; private set; }

    public OrganizationID OrganizationID { get; private init; }
    public required Organization Organization { get; init; }
    

    public ICollection<UserRole> UserRoles { get; init; } = null!;
    public ICollection<RolePermission> Permissions { get; init; } = null!;

    public static Role Create(string name, string description, Organization organization)
    {
        return new Role
        { 
            Name = name,
            Description = description,
            Organization = organization,
            IsActive = true,
        };
    }
    
    public void Activate() => IsActive = true;
    public void Deactivate() => IsActive = false;
}
