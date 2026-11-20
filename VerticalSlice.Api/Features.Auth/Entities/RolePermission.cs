namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct RolePermissionId;

public sealed record RolePermission : IAuditableEntity<RolePermissionId>
{
    private RolePermission()
    {
    }

    #region AuditTrail
    
    public RolePermissionId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }
    
    #endregion

    public RoleId RoleId { get; private init; }
    public required Role Role { get; init; }
    
    public PermissionId PermissionId { get; private init; }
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
