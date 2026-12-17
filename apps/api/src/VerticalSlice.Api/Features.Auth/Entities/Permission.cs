namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct PermissionId;

public sealed partial class Permission : IAuditableEntity<PermissionId>, IVersioned
{
    private Permission()
    {
    }

    #region AuditTrail

    public PermissionId Id { get; init; }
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

    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public ICollection<RolePermission> RolePermissions { get; private set; } = [];
    public ICollection<PermissionFeatureSettings> FeatureSettings { get; private set; } = [];

    public static Permission Create(string name, string description)
    {
        Permission permission = new Permission
        {
            Name = name,
            Description = description
        };

        permission.Activate();

        return permission;
    }

    public Permission UpdateName(string name)
    {
        Name = name.Trim();

        return this;
    }

    public Permission UpdateDescription(string description)
    {
        Description = description.Trim();

        return this;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    public void AddRole(Role role) => RolePermissions.Add(RolePermission.Create(role, this));

}
