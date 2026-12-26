using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Organizations.Commands;

using OrganizationActivateOutcome = Outcome<
    OrganizationViewModel,
    OrganizationErrors.NotFound,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>Activate an organization</summary>
/// <remarks>
/// Makes the organization active, whatever its status, and returns it. A suspended organization's members get back,
/// from the next request, everything they had: its members, roles and data were never changed by the suspension. An
/// organization that's already active is returned unchanged, so the call is safe to retry. Only a system admin can; anyone
/// else gets a <see cref="RequestErrors.Forbidden">403</see>.
/// </remarks>
[Authorize]
[ActionCommand(Routes.Organizations.Activate)]
public sealed record OrganizationActivateCommand(
        [FromRoute] OrganizationId Id
    ) : ISystemAdminRequest, IHasRequestPromises<OrganizationActivateCommand>
{
    public static void Promises(RequestPromises<OrganizationActivateCommand> it) => it
        .IsAbout<Organization>()
            .SeenBy(Audience.SignedIn)
            .OthersGet<OrganizationErrors.NotFound>()
        .IsSentBy(Audience.SystemAdmins)
        .Does((organization, request, caller) => organization.Activate())
            .SentAgain().ChangesNothing();
}

public sealed class OrganizationActivateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserAccess access
    ) : IRequestHandler<OrganizationActivateCommand, OrganizationActivateOutcome>
{
    public async Task<OrganizationActivateOutcome> HandleAsync(OrganizationActivateCommand request, CancellationToken cancellationToken)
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
        if (organization.Status == OrganizationStatus.Active)
            return await ReadAsync(visibleOrganizations, request.Id, cancellationToken);

        organization.Activate();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<OrganizationActivateOutcome>();

        return await ReadAsync(visibleOrganizations, request.Id, cancellationToken);
    }

    // Read back as GET /organizations/{id} reads it, addresses included.
    private static async Task<OrganizationActivateOutcome> ReadAsync(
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
