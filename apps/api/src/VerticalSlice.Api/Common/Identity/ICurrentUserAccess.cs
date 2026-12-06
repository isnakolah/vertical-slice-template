using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>
/// What the signed-in user may see and manage. The whole access model is here:
/// <list type="bullet">
/// <item>You see yourself and the people in organizations you're an active member of. Anyone else, and anything of an
/// organization you're not in, is a 404: the same answer as an ID that doesn't exist.</item>
/// <item>You edit and delete only yourself.</item>
/// <item>An <b>organization admin</b> (<see cref="OrganizationUser.IsAdmin"/>) adds and activates their organization's
/// members, and sets its features and theirs.</item>
/// <item>A <b>system admin</b> (<see cref="ApplicationUser.IsSystemAdmin"/>) sees everyone, can do what any organization's
/// admin can, and alone manages roles, permissions and kill switches.</item>
/// </list>
/// Something you can see but not change is a 403, <see cref="RequestErrors.Forbidden"/>.
/// </summary>
/// <remarks>
/// Read from the database, never from the access token: someone who stops being an admin stops at once, not when their
/// token expires. Whether the caller is a system admin is read once per request and kept for the rest of it.
/// </remarks>
public interface ICurrentUserAccess
{
    /// <summary>The users the caller can see. Start from this rather than from every user, and the rest are never found.</summary>
    Task<IQueryable<ApplicationUser>> VisibleUsersAsync(CancellationToken cancellationToken);

    /// <summary>The organizations the caller is an active member of; every one, for a system admin.</summary>
    Task<IQueryable<Organization>> VisibleOrganizationsAsync(CancellationToken cancellationToken);

    /// <summary>The memberships the caller manages: of organizations they're an admin of; every one, for a system admin.</summary>
    Task<IQueryable<OrganizationUser>> ManagedMembershipsAsync(CancellationToken cancellationToken);

    /// <summary>Null for a system admin, otherwise the 403.</summary>
    Task<RequestErrors.Forbidden?> RequireSystemAdminAsync(CancellationToken cancellationToken);

    /// <summary>Null when the caller is an admin of the organization, or a system admin; otherwise the 403.</summary>
    Task<RequestErrors.Forbidden?> RequireAdminOfAsync(OrganizationId organizationId, CancellationToken cancellationToken);

    /// <summary>Null when the caller is an admin of an organization the user belongs to, or a system admin; otherwise the 403.</summary>
    Task<RequestErrors.Forbidden?> RequireAdminOfAsync(ApplicationUserId userId, CancellationToken cancellationToken);
}
