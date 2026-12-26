using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Organizations.Commands;

using OrganizationSuspendOutcome = Outcome<
    OrganizationViewModel,
    OrganizationErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>Suspend an organization</summary>
/// <remarks>
/// Suspends the organization and returns it. From the next request its members are treated as if they weren't members:
/// the organization, its members and its data answer them with a 404. They keep their account and their other
/// organizations, and nothing of the organization is deleted, so <see cref="OrganizationActivateCommand"/> gives it all
/// back. A system admin still sees it. An organization that's already suspended is returned unchanged, so the call is safe
/// to retry. Only a system admin can; anyone else gets a <see cref="RequestErrors.Forbidden">403</see>.
/// </remarks>
[Authorize]
[ActionCommand(Routes.Organizations.Suspend)]
public sealed record OrganizationSuspendCommand(
        [FromRoute] OrganizationId Id
    ) : ISystemAdminRequest, IHasRequestPromises<OrganizationSuspendCommand>
{
    public static void Promises(RequestPromises<OrganizationSuspendCommand> it) => it
        .IsAbout<Organization>()
            .SeenBy(Audience.SignedIn)
            .OthersGet<OrganizationErrors.NotFound>()
        .IsSentBy(Audience.SystemAdmins)
        .Does((organization, request, caller) => organization.Suspend())
            .Afterwards<Queries.GetOrganizationByIdQuery>().Succeeds()
            .SentAgain().ChangesNothing();
}

public sealed class OrganizationSuspendCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access
    ) : IRequestHandler<OrganizationSuspendCommand, OrganizationSuspendOutcome>
{
    public async Task<OrganizationSuspendOutcome> HandleAsync(OrganizationSuspendCommand request, CancellationToken cancellationToken)
    {
        // Only a system admin gets here, and sees every organization, a suspended one included.
        IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

        (Organization organization, OrganizationErrors.NotFound? error) = await visibleOrganizations
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == request.Id,
                onMissing: () => new OrganizationErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is OrganizationErrors.NotFound)
            return error;

        // The target state already holds: nothing to save.
        if (organization.Status == OrganizationStatus.Suspended)
            return await ReadAsync(visibleOrganizations, request.Id, cancellationToken);

        organization.Suspend();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<OrganizationSuspendOutcome>();

        return await ReadAsync(visibleOrganizations, request.Id, cancellationToken);
    }

    // Read back as GET /organizations/{id} reads it, addresses included.
    private static async Task<OrganizationSuspendOutcome> ReadAsync(
        IQueryable<Organization> organizations, OrganizationId id, CancellationToken cancellationToken)
    {
        (OrganizationViewModel organization, OrganizationErrors.NotFound? error) = await organizations
            .Where(existing => existing.Id == id)
            .ProjectToOrganizationViewModel()
            .FirstOrErrorAsync(
                predicate: _ => true,
                onMissing: () => new OrganizationErrors.NotFound(id),
                cancellationToken: cancellationToken);

        if (error is OrganizationErrors.NotFound)
            return error;

        return organization;
    }
}
