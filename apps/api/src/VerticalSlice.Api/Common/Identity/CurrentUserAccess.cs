using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api;

/// <inheritdoc cref="ICurrentUserAccess" />
/// <remarks>
/// Whether the caller is a system admin is read from the database once per scope, a request, and kept for the rest of
/// it. The scopes below branch on it in C#: a system admin's query has no access predicate at all, and anyone else's
/// is a semi-join on their own memberships, which the database can answer with index seeks.
/// </remarks>
/// <param name="dbContext">Where memberships and the system admin flag are read.</param>
/// <param name="currentUser">Who is calling: only their ID is taken from the token.</param>
public sealed class CurrentUserAccess(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser
    ) : ICurrentUserAccess
{
    private bool? _isSystemAdmin;

    // Deleted rows are excluded explicitly, not left to the soft-delete filter: a query that turns it off, as PageAsync
    // does to look up its cursor, mustn't count a deleted admin or membership.
    private IQueryable<ApplicationUser> CallerAsSystemAdmin()
    {
        ApplicationUserId callerId = currentUser.UserId;

        return dbContext
            .GetQueryable<ApplicationUser>()
            .Where(user => user.Id == callerId && user.IsSystemAdmin && user.IsActive && !user.IsDeleted);
    }

    // A suspended organization's memberships count for nothing, so its members are treated as strangers to it.
    private IQueryable<OrganizationUser> CallersMemberships()
    {
        ApplicationUserId callerId = currentUser.UserId;
        IQueryable<OrganizationId> suspended = SuspendedOrganizationIds();

        return dbContext
            .GetQueryable<OrganizationUser>()
            .Where(member => member.UserId == callerId
                             && member.Status == OrganizationUserStatus.Active
                             && !member.IsDeleted
                             && !suspended.Contains(member.OrganizationId));
    }

    // By ID, not through member.Organization: the navigation would bring the organization's own tenant filter, a
    // membership subquery, into every membership check.
    private IQueryable<OrganizationId> SuspendedOrganizationIds() =>
        dbContext
            .GetQueryable<Organization>()
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(organization => organization.Status == OrganizationStatus.Suspended)
            .Select(organization => organization.Id);

    private IQueryable<OrganizationId> CallersOrganizationIds() =>
        CallersMemberships().Select(member => member.OrganizationId);

    private IQueryable<OrganizationId> AdministeredOrganizationIds() =>
        CallersMemberships().Where(member => member.IsAdmin).Select(member => member.OrganizationId);

    private async Task<bool> IsSystemAdminAsync(CancellationToken cancellationToken) =>
        _isSystemAdmin ??= await CallerAsSystemAdmin().AnyAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IQueryable<ApplicationUser>> VisibleUsersAsync(CancellationToken cancellationToken)
    {
        IQueryable<ApplicationUser> users = dbContext.GetQueryable<ApplicationUser>();

        if (await IsSystemAdminAsync(cancellationToken))
            return users;

        ApplicationUserId callerId = currentUser.UserId;
        IQueryable<OrganizationId> mine = CallersOrganizationIds();

        // The caller, and everyone with a membership of an organization the caller is an active member of. One set of
        // IDs the users are semi-joined to, rather than "is me OR exists a shared membership", which can't seek.
        IQueryable<ApplicationUserId> visibleIds = dbContext
            .GetQueryable<OrganizationUser>()
            .Where(theirs => !theirs.IsDeleted && mine.Contains(theirs.OrganizationId))
            .Select(theirs => theirs.UserId)
            .Concat(users.Where(user => user.Id == callerId).Select(user => user.Id));

        return users.Where(user => visibleIds.Contains(user.Id));
    }

    /// <inheritdoc/>
    public async Task<IQueryable<Organization>> VisibleOrganizationsAsync(CancellationToken cancellationToken)
    {
        // Replaces the tenant filter with the same rule plus the system admin's exception.
        IQueryable<Organization> organizations = dbContext
            .GetQueryable<Organization>()
            .IgnoreQueryFilters([QueryFilters.Tenant]);

        if (await IsSystemAdminAsync(cancellationToken))
            return organizations;

        IQueryable<OrganizationId> mine = CallersOrganizationIds();

        return organizations.Where(organization => mine.Contains(organization.Id));
    }

    /// <inheritdoc/>
    public async Task<IQueryable<OrganizationUser>> ManagedMembershipsAsync(CancellationToken cancellationToken)
    {
        IQueryable<OrganizationUser> memberships = dbContext.GetQueryable<OrganizationUser>();

        if (await IsSystemAdminAsync(cancellationToken))
            return memberships;

        IQueryable<OrganizationId> administered = AdministeredOrganizationIds();

        return memberships.Where(membership => administered.Contains(membership.OrganizationId));
    }

    /// <inheritdoc/>
    public async Task<RequestErrors.Forbidden?> RequireSystemAdminAsync(CancellationToken cancellationToken) =>
        await IsSystemAdminAsync(cancellationToken) ? null : new RequestErrors.Forbidden();

    /// <inheritdoc/>
    public Task<RequestErrors.Forbidden?> RequireAdminOfAsync(OrganizationId organizationId, CancellationToken cancellationToken) =>
        RequireSystemAdminOrAnyOfAsync(
            CallersMemberships().Where(member => member.IsAdmin && member.OrganizationId == organizationId),
            cancellationToken);

    /// <inheritdoc/>
    public Task<RequestErrors.Forbidden?> RequireAdminOfAsync(ApplicationUserId userId, CancellationToken cancellationToken)
    {
        IQueryable<OrganizationId> administered = AdministeredOrganizationIds();

        // Someone who belongs to no organization, such as a first provider sign-in, is managed by system admins alone.
        return RequireSystemAdminOrAnyOfAsync(
            dbContext
                .GetQueryable<OrganizationUser>()
                .Where(membership => membership.UserId == userId && administered.Contains(membership.OrganizationId)),
            cancellationToken);
    }

    /// <summary>
    /// Null when the caller is a system admin or <paramref name="grants"/> has a row; otherwise the 403. Asks both in
    /// one query when it doesn't yet know whether the caller is a system admin, and remembers the answer.
    /// </summary>
    private async Task<RequestErrors.Forbidden?> RequireSystemAdminOrAnyOfAsync(IQueryable<OrganizationUser> grants, CancellationToken cancellationToken)
    {
        if (_isSystemAdmin is bool isSystemAdmin)
            return isSystemAdmin || await grants.AnyAsync(cancellationToken) ? null : new RequestErrors.Forbidden();

        const int SystemAdmin = 1;
        const int Granted = 2;

        int[] reasons = await CallerAsSystemAdmin()
            .Select(_ => SystemAdmin)
            .Union(grants.Select(_ => Granted))
            .ToArrayAsync(cancellationToken);

        _isSystemAdmin = reasons.Contains(SystemAdmin);

        return reasons.Length > 0 ? null : new RequestErrors.Forbidden();
    }
}
