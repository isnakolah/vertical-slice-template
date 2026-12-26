using System.Linq.Expressions;
using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct UserRoleId;

public sealed class UserRole : IAuditableEntity<UserRoleId>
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

    /// <summary>Returns a condition that holds for the roles a member has in the organization of their membership.</summary>
    /// <param name="member">The membership.</param>
    public static Expression<Func<UserRole, bool>> HeldBy(OrganizationUser member)
    {
        ApplicationUserId userId = member.UserId;
        OrganizationId organizationId = member.OrganizationId;

        return held => held.ApplicationUserId == userId && held.Role.OrganizationId == organizationId && !held.IsDeleted;
    }

    /// <summary>Returns a condition that holds for the roles a member has in any other organization.</summary>
    /// <param name="member">The membership.</param>
    public static Expression<Func<UserRole, bool>> HeldElsewhereBy(OrganizationUser member)
    {
        ApplicationUserId userId = member.UserId;
        OrganizationId organizationId = member.OrganizationId;

        return held => held.ApplicationUserId == userId && held.Role.OrganizationId != organizationId && !held.IsDeleted;
    }
}
