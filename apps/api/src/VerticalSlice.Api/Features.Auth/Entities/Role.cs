using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct RoleId;

public sealed partial class Role : IAuditableEntity<RoleId>, IVersioned
{
    private Role()
    {
    }

    #region AuditTrail

    public RoleId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    /// <summary>Counts saves; the concurrency token, and the resource's ETag. Set by the database context.</summary>
    public long Version { get; init; }

    #endregion

    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool IsActive { get; private set; }

    public OrganizationId OrganizationId { get; private init; }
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
