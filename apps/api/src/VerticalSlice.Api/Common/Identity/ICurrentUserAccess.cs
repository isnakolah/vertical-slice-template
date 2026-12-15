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
    /// <summary>Returns a query over the users the caller can see.</summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IQueryable<ApplicationUser>> VisibleUsersAsync(CancellationToken cancellationToken);

    /// <summary>Returns a query over the organizations the caller is an active member of, or all of them for a system admin.</summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IQueryable<Organization>> VisibleOrganizationsAsync(CancellationToken cancellationToken);

    /// <summary>Returns a query over the memberships of organizations the caller administers, or all of them for a system admin.</summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IQueryable<OrganizationUser>> ManagedMembershipsAsync(CancellationToken cancellationToken);

    /// <summary>Requires the caller to be a system admin.</summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>Null if the caller is allowed; otherwise, the error.</returns>
    /// <remarks>To restrict a whole request to system admins, mark it <see cref="ISystemAdminRequest"/>.</remarks>
    Task<RequestErrors.Forbidden?> RequireSystemAdminAsync(CancellationToken cancellationToken);

    /// <summary>Requires the caller to be an admin of an organization, or a system admin.</summary>
    /// <param name="organizationId">The organization to check.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>Null if the caller is allowed; otherwise, the error.</returns>
    /// <remarks>An organization that doesn't exist is refused too. To answer 404, look it up first.</remarks>
    Task<RequestErrors.Forbidden?> RequireAdminOfAsync(OrganizationId organizationId, CancellationToken cancellationToken);

    /// <summary>Requires the caller to be an admin of an organization the user belongs to, or a system admin.</summary>
    /// <param name="userId">The user to check.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>Null if the caller is allowed; otherwise, the error.</returns>
    /// <remarks>Callers who aren't admins are refused even for themselves. To answer 404 for a missing user, look them up first.</remarks>
    Task<RequestErrors.Forbidden?> RequireAdminOfAsync(ApplicationUserId userId, CancellationToken cancellationToken);
}
