namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct UserRoleId;

public sealed record UserRole : IAuditableEntity<UserRoleId>
{
    private UserRole()
    {
    }

    #region AuditTrail

    public UserRoleId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public RoleId RoleId { get; private init; }
    public required Role Role { get; init; } = null!;

    public ApplicationUserId ApplicationUserId { get; private init; }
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
