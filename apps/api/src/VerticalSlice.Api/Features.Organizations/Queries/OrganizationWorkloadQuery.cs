using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations.Queries;

using OrganizationWorkloadOutcome = Outcome<
    Page<MemberWorkload>,
    OrganizationErrors.NotFound,
    RequestErrors.Forbidden,
    RequestErrors.Invalid>;

/// <summary>See how busy each member is</summary>
/// <remarks>
/// Returns every active member of the organization with their open, overdue and recently completed todos, as
/// { <see cref="Page{T}.Data"/> }. A todo counts for the member who created it. The list isn't paged. Whoever has the most
/// overdue todos comes first, then the most open ones, then by last name. A member with no todos is listed with zeros.
/// <see cref="MemberWorkload.CompletedCount"/> covers the last <paramref name="Days"/> days, from 1 to 90 (default
/// 7). Pass <paramref name="OverdueOnly"/> as true for only the members with something overdue. Needs an admin of the
/// organization, or a system admin: another member gets a <see cref="RequestErrors.Forbidden">403</see>, and anyone else a
/// <see cref="OrganizationErrors.NotFound">404</see>.
/// </remarks>
/// <param name="Days">How many days back completed todos count, from 1 to 90.</param>
/// <param name="OverdueOnly">Pass true for only the members with something overdue.</param>
[Authorize]
[FeatureFlag(FeatureKeys.Organizations.GetWorkload, FeatureKind.Operational)]
[Query(Routes.Organizations.Workload)]
public sealed record OrganizationWorkloadQuery(
        [FromRoute] OrganizationId OrganizationId,
        [FromQuery] int Days = 7,
        [FromQuery] bool OverdueOnly = false
    ) : IValidatable, IHasRequestPromises<OrganizationWorkloadQuery>
{
    public static void Promises(RequestPromises<OrganizationWorkloadQuery> it) => it
        .IsAbout<Organization>()
            .SeenBy(Audience.ItsMembers | Audience.SystemAdmins)
            .OthersGet<OrganizationErrors.NotFound>()
        .IsSentBy(Audience.ItsAdmins | Audience.SystemAdmins)
        .Reads();

    public void Validate(Rules rules) => rules.For(Days).Between(1, 90);
}

public sealed class OrganizationWorkloadQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess userAccess,
        IDateTimeService dateTime
    ) : IRequestHandler<OrganizationWorkloadQuery, OrganizationWorkloadOutcome>
{
    public async Task<OrganizationWorkloadOutcome> HandleAsync(OrganizationWorkloadQuery request, CancellationToken cancellationToken)
    {
        RequestErrors.Forbidden? forbiddenError = await userAccess.RequireAdminOfAsync(request.OrganizationId, cancellationToken);

        IQueryable<Organization> visibleOrganizations = await userAccess.VisibleOrganizationsAsync(cancellationToken);
        IQueryable<Organization> organization = visibleOrganizations.Where(org => org.Id == request.OrganizationId);

        if (forbiddenError is RequestErrors.Forbidden)
        {
            if (await organization.AnyAsync(cancellationToken))
                return forbiddenError;

            return new OrganizationErrors.NotFound(request.OrganizationId);
        }

        MemberWorkload[] memberWorkloads = await GetWorkloadsAsync(organization, request, cancellationToken);

        return new Page<MemberWorkload>(memberWorkloads, null);
    }

    // Groups the todos by who created them before joining, so they're read once rather than once per member.
    private async Task<MemberWorkload[]> GetWorkloadsAsync(
        IQueryable<Organization> organization,
        OrganizationWorkloadQuery request,
        CancellationToken cancellationToken)
    {
        DateTime now = dateTime.UtcNow;
        DateOnly today = DateOnly.FromDateTime(now);
        DateTime completedSince = now.AddDays(-request.Days);

        var todoCounts = dbContext
            .GetQueryable<Todo>()
            .Where(todo => todo.OrganizationId == request.OrganizationId)
            .Where(todo => !todo.IsCompleted || todo.CompletedOn >= completedSince)
            .GroupBy(todo => todo.CreatedById)
            .Select(created => new
            {
                UserId = created.Key,
                Open = created.Count(todo => !todo.IsCompleted),
                Overdue = created.Count(todo => !todo.IsCompleted && todo.DueDate < today),
                Completed = created.Count(todo => todo.IsCompleted),
                NextDueDate = created.Min(todo => todo.IsCompleted ? null : todo.DueDate)
            });

        return await organization
            .SelectMany(org => org.OrganizationUsers.Where(orgUser => orgUser.Status == OrganizationUserStatus.Active))
            .LeftJoin(
                todoCounts,
                orgUser => (ApplicationUserId?)orgUser.UserId,
                counts => counts.UserId,
                (orgUser, counts) => new
                {
                    orgUser.Id,
                    Workload = new MemberWorkload
                    {
                        UserId = orgUser.UserId,
                        FirstName = orgUser.User.FirstName,
                        LastName = orgUser.User.LastName,
                        OpenCount = (int?)counts!.Open ?? 0,
                        OverdueCount = (int?)counts!.Overdue ?? 0,
                        CompletedCount = (int?)counts!.Completed ?? 0,
                        NextDueDate = counts!.NextDueDate
                    }
                })
            .ConditionalWhere(
                condition: request.OverdueOnly,
                predicate: row => row.Workload.OverdueCount > 0)
            .OrderByDescending(row => row.Workload.OverdueCount)
            .ThenByDescending(row => row.Workload.OpenCount)
            .ThenBy(row => row.Workload.LastName)
            .ThenBy(row => row.Id)
            .Select(row => row.Workload)
            .ToArrayAsync(cancellationToken);
    }
}
