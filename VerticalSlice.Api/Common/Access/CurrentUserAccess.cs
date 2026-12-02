using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api;

/// <inheritdoc cref="ICurrentUserAccess" />
public sealed class CurrentUserAccess(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser
    ) : ICurrentUserAccess
{
    // Deleted rows are excluded explicitly, not left to the soft-delete filter: a query that turns it off, as PageAsync
    // does to look up its cursor, mustn't count a deleted admin or membership.
    private IQueryable<ApplicationUser> CallerAsSystemAdmin()
    {
        ApplicationUserId callerId = currentUser.UserId;

        return dbContext
            .GetQueryable<ApplicationUser>()
            .Where(user => user.Id == callerId && user.IsSystemAdmin && user.IsActive && !user.IsDeleted);
    }

    private IQueryable<OrganizationUser> CallersMemberships()
    {
        ApplicationUserId callerId = currentUser.UserId;

        return dbContext
            .GetQueryable<OrganizationUser>()
            .Where(member => member.UserId == callerId && member.Status == OrganizationUserStatus.Active && !member.IsDeleted);
    }

    public IQueryable<ApplicationUser> VisibleUsers()
    {
        ApplicationUserId callerId = currentUser.UserId;
        IQueryable<ApplicationUser> systemAdmin = CallerAsSystemAdmin();
        IQueryable<OrganizationUser> mine = CallersMemberships();
        IQueryable<OrganizationUser> memberships = dbContext.GetQueryable<OrganizationUser>();

        return dbContext
            .GetQueryable<ApplicationUser>()
            .Where(user =>
                user.Id == callerId
                || systemAdmin.Any()
                || memberships.Any(theirs =>
                    theirs.UserId == user.Id
                    && !theirs.IsDeleted
                    && mine.Any(member => member.OrganizationId == theirs.OrganizationId)));
    }

    public IQueryable<Organization> VisibleOrganizations()
    {
        IQueryable<ApplicationUser> systemAdmin = CallerAsSystemAdmin();
        IQueryable<OrganizationUser> mine = CallersMemberships();

        // Replaces the tenant filter with the same rule plus the system admin's exception.
        return dbContext
            .GetQueryable<Organization>()
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(organization => systemAdmin.Any() || mine.Any(member => member.OrganizationId == organization.Id));
    }

    public IQueryable<OrganizationUser> ManagedMemberships()
    {
        IQueryable<ApplicationUser> systemAdmin = CallerAsSystemAdmin();
        IQueryable<OrganizationUser> administered = CallersMemberships().Where(member => member.IsAdmin);

        return dbContext
            .GetQueryable<OrganizationUser>()
            .Where(membership => systemAdmin.Any() || administered.Any(admin => admin.OrganizationId == membership.OrganizationId));
    }

    public async Task<RequestErrors.Forbidden?> RequireSystemAdminAsync(CancellationToken cancellationToken) =>
        await CallerAsSystemAdmin().AnyAsync(cancellationToken) ? null : new RequestErrors.Forbidden();

    public async Task<RequestErrors.Forbidden?> RequireAdminOfAsync(OrganizationId organizationId, CancellationToken cancellationToken)
    {
        bool isAdmin = await CallersMemberships().AnyAsync(member => member.IsAdmin && member.OrganizationId == organizationId, cancellationToken);

        return isAdmin ? null : await RequireSystemAdminAsync(cancellationToken);
    }

    public async Task<RequestErrors.Forbidden?> RequireAdminOfAsync(ApplicationUserId userId, CancellationToken cancellationToken)
    {
        bool isAdmin = await ManagedMemberships().AnyAsync(membership => membership.UserId == userId, cancellationToken);

        // Someone who belongs to no organization, such as a first provider sign-in, is managed by system admins alone.
        return isAdmin ? null : await RequireSystemAdminAsync(cancellationToken);
    }
}
