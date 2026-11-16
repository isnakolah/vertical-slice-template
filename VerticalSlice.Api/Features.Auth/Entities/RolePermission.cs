namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct RolePermissionID;

public sealed record RolePermission : IAuditableEntity<RolePermissionID>
{
    private RolePermission()
    {
    }

    #region AuditTrail
    
    public RolePermissionID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }
    
    #endregion

    public RoleID RoleID { get; private init; }
    public required Role Role { get; init; }
    
    public PermissionID PermissionID { get; private init; }
    public required Permission Permission { get; init; }

    public static RolePermission Create(Role role, Permission permission)
    {
        return new RolePermission
        {
            Role = role,
            Permission = permission,
        };
    }
    
}
