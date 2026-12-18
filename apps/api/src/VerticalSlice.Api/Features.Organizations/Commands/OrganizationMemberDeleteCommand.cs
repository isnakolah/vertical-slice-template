using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Organizations.Queries;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations.Commands;

using OrganizationMemberDeleteOutcome = Outcome<
    Done,
    OrganizationErrors.NotFound,
    RequestErrors.Forbidden,
    OrganizationErrors.MemberNotFound,
    OrganizationErrors.LastAdmin,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>Remove a member from an organization</summary>
/// <remarks>
/// Soft-deletes the membership <paramref name="MemberId"/>, the id the member list shows, and takes away the member's roles
/// in the organization. They lose access to it at once, even with an access token issued before; their account and their
/// other memberships stay. Needs an admin of the organization, or a system admin: another member gets a
/// <see cref="RequestErrors.Forbidden">403</see>, and anyone else a <see cref="OrganizationErrors.NotFound">404</see>, as
/// for an organization that doesn't exist. A membership that's already removed is a
/// <see cref="OrganizationErrors.MemberNotFound">404</see>: a client retrying after a timeout should treat that as gone.
/// The organization's only active admin can't be removed: <see cref="OrganizationErrors.LastAdmin">409</see>.
/// </remarks>
[Authorize]
[DeleteCommand(Routes.Organizations.Member)]
public sealed record OrganizationMemberDeleteCommand(
        [FromRoute] OrganizationId OrganizationId,
        [FromRoute] OrganizationUserId MemberId
    ) : IHasRequestPromises<OrganizationMemberDeleteCommand>
{
    public static void Promises(RequestPromises<OrganizationMemberDeleteCommand> it) => it
        .IsAbout<OrganizationUser>()
            .SeenAs<OrganizationMemberGetListQuery>()
        .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
        .Deletes()
            .SentAgainGets<OrganizationErrors.MemberNotFound>()
            .Refuses<OrganizationErrors.LastAdmin>(when: (membership, saved) =>
                membership.IsAdmin && saved.None(OrganizationUser.OtherActiveAdminsOf(membership)))
            .AndDeletesEvery<UserRole>(which: (role, membership, request, caller) =>
                role.ApplicationUserId == membership.UserId && role.Role.OrganizationId == membership.OrganizationId)
            .AlsoChanges<Organization>(because: "removing an admin moves its version on, so two admins removing each other at once can't both succeed");
}

public sealed class OrganizationMemberDeleteCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access
    ) : IRequestHandler<OrganizationMemberDeleteCommand, OrganizationMemberDeleteOutcome>
{
    public async Task<OrganizationMemberDeleteOutcome> HandleAsync(OrganizationMemberDeleteCommand request, CancellationToken cancellationToken)
    {
        // An organization you're not an active member of: the same 404 as one that doesn't exist, whatever the member.
        IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

        (Organization organization, OrganizationErrors.NotFound? notFound) = await visibleOrganizations
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.OrganizationId,
                onMissing: () => new OrganizationErrors.NotFound(request.OrganizationId),
                cancellationToken: cancellationToken);

        if (notFound is OrganizationErrors.NotFound)
            return notFound;

        RequestErrors.Forbidden? forbidden = await access.RequireAdminOfAsync(request.OrganizationId, cancellationToken);

        if (forbidden is RequestErrors.Forbidden)
            return forbidden;

        // By the organization's ID, not its navigation: joining the organization brings back the tenant filter, which
        // would hide another organization's members from a system admin.
        (OrganizationUser membership, OrganizationErrors.MemberNotFound? memberNotFound) = await dbContext
            .GetQueryable<OrganizationUser>()
            .FirstOrErrorAsync(
                predicate: orgMember => orgMember.Id == request.MemberId && orgMember.OrganizationId == request.OrganizationId,
                onMissing: () => new OrganizationErrors.MemberNotFound(request.MemberId, request.OrganizationId),
                cancellationToken: cancellationToken);

        if (memberNotFound is OrganizationErrors.MemberNotFound)
            return memberNotFound;

        if (membership.IsAdmin)
        {
            bool anotherAdminRemains = await dbContext
                .GetQueryable<OrganizationUser>()
                .AnyAsync(OrganizationUser.OtherActiveAdminsOf(membership), cancellationToken);

            if (!anotherAdminRemains)
                return new OrganizationErrors.LastAdmin(request.OrganizationId);

            // Two admins removing each other at once would each see the other remain. Saving the organization too moves
            // its version on, so the second save fails with a 409 instead of leaving the organization with no admin.
            dbContext.Update(organization);
        }

        // Roles belong to an organization: the member keeps their roles in any other.
        UserRole[] roles = await dbContext
            .GetQueryable<UserRole>()
            .Where(userRole => userRole.ApplicationUserId == membership.UserId && userRole.Role.OrganizationId == request.OrganizationId)
            .ToArrayAsync(cancellationToken);

        dbContext.RemoveRange(roles);
        dbContext.Delete(membership);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<OrganizationMemberDeleteOutcome>();

        return Done.Value;
    }
}
