namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct PermissionID;

public sealed record Permission : IAuditableEntity<PermissionID>
{
    private Permission()
    {
    }

    #region AuditTrail

    public PermissionID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public ICollection<RolePermission> RolePermissions { get; private set; } = null!;
    public ICollection<PermissionFeatureSettings> FeatureSettings { get; private set; } = [];

    public static Permission Create(string name, string description)
    {
        var permission = new Permission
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
