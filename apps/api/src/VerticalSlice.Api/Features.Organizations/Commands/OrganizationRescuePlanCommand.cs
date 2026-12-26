using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Features.Organizations.Commands;

using OrganizationRescuePlanOutcome = Outcome<
    RescuePlan,
    OrganizationErrors.NotFound,
    RequestErrors.Forbidden,
    OrganizationErrors.RescuePlanOutdated,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Rescue an organization's overdue todos</summary>
/// <remarks>
/// Gives overdue todos new due dates over the coming working days, without overloading any member or the organization, and
/// returns the plan. Preview it first, then send its <see cref="RescuePlan.Fingerprint"/> back to save exactly that plan: if
/// the todos changed in between, nothing is saved and the answer is a
/// <see cref="OrganizationErrors.RescuePlanOutdated">409</see>. It saves every move or none. Todos with no room keep their
/// date. Needs an admin of the organization, or a system admin: another member gets a
/// <see cref="RequestErrors.Forbidden">403</see>, and anyone else a <see cref="OrganizationErrors.NotFound">404</see>.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.Organizations.RescuePlan, FeatureKind.Operational)]
[ActionCommand(Routes.Organizations.RescuePlan)]
public sealed record OrganizationRescuePlanCommand(
        [FromRoute] OrganizationId OrganizationId,
        [FromBody] RescuePlanRequestDTO Plan
    ) : IHasRequestPromises<OrganizationRescuePlanCommand>
{
    public static void Promises(RequestPromises<OrganizationRescuePlanCommand> it) => it
        .IsAbout<Organization>()
            .SeenBy(Audience.ItsMembers | Audience.SystemAdmins)
            .OthersGet<OrganizationErrors.NotFound>()
        .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
        .Answers()
            .AlsoChanges<Todo>(because: "overdue todos get a new due date");
}

// TODO(you): Help an organization catch up on overdue work.
//
// An organization has fallen behind. Rescheduling everything for
// tomorrow would simply move the problem to another day.
//
// Design a rescue plan that distributes overdue todos fairly across
// the coming working days, taking into account the work each member
// already has scheduled.
//
// What makes a good rescue plan?
//
// - Nobody receives more work than their daily limit allows.
// - The organization stays within its daily capacity.
// - Every member gets a chance to catch up before another gets
//   a second turn.
// - Older work takes priority within each turn.
// - Work is scheduled as early as capacity allows.
// - Anything that cannot be accommodated keeps its original date.
//
// An administrator should be able to preview the distribution,
// understand what will change and see how much work remains overdue.
//
// Applying a plan must be safe, even when several people are
// making changes at the same time.
//
// Your solution should remain efficient for an organization with
// 500 members and 100,000 todos.
public sealed class OrganizationRescuePlanCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess userAccess
    ) : IRequestHandler<OrganizationRescuePlanCommand, OrganizationRescuePlanOutcome>
{
    public async Task<OrganizationRescuePlanOutcome> HandleAsync(OrganizationRescuePlanCommand request, CancellationToken cancellationToken)
    {
        Todo[] overdueTodos = await dbContext
            .GetQueryable<Todo>()
            
    }
}
