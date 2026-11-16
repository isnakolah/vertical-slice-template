namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct UserRoleID;

public sealed record UserRole : IAuditableEntity<UserRoleID>
{
    private UserRole()
    {
    }

    #region AuditTrail

    public UserRoleID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public RoleID RoleID { get; private init; }
    public required Role Role { get; init; } = null!;

    public ApplicationUserID ApplicationUserID { get; private init; }
    public required ApplicationUser ApplicationUser { get; init; } = null!;

    public static UserRole Create(Role role, ApplicationUser user)
    {
        return new UserRole
        {
            Role = role,
            ApplicationUser = user,
        };
    }
}
