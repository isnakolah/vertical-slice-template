using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.AspNetCore.Mvc;

using VerticalSlice.Api.Features.Organizations.ViewModels;
namespace VerticalSlice.Api.Features.Organizations.Queries;

using GetOrganizationByIdOutcome = Outcome<
    OrganizationViewModel,
    OrganizationErrors.NotFound,
    RequestErrors.Invalid>;

/// <summary>Get organization by ID</summary>
/// <remarks>
/// Returns an organization you belong to, with its version in ETag; a system admin can read any. Another organization is a
/// <see cref="OrganizationErrors.NotFound">404</see>, the same as one that doesn't exist.
/// </remarks>
[Authorize]
[Query(Routes.Organizations.Item)]
public sealed record GetOrganizationByIdQuery(
        [FromRoute] OrganizationId Id
    ) : IValidatable, IHasRequestPromises<GetOrganizationByIdQuery>
{
    public static void Promises(RequestPromises<GetOrganizationByIdQuery> it) => it
        .IsAbout<Organization>().SeenBy(Audience.ItsMembers | Audience.SystemAdmins).OthersGet<OrganizationErrors.NotFound>()
        .IsSentBy(Audience.ItsMembers | Audience.SystemAdmins)
        .Reads();

    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

public sealed class GetOrganizationByIdQueryHandler(
        ICurrentUserAccess access
    ) : IRequestHandler<GetOrganizationByIdQuery, GetOrganizationByIdOutcome>
{
    public async Task<GetOrganizationByIdOutcome> HandleAsync(GetOrganizationByIdQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Organization> visibleOrganizations = await access.VisibleOrganizationsAsync(cancellationToken);

        (OrganizationViewModel organization, OrganizationErrors.NotFound? error) = await visibleOrganizations
            .Where(organization => organization.Id == request.Id)
            .ProjectToOrganizationViewModel()
            .FirstOrErrorAsync(
                predicate: _ => true,
                onMissing: () => new OrganizationErrors.NotFound(request.Id),
                cancellationToken: cancellationToken);

        if (error is OrganizationErrors.NotFound)
            return error;

        return organization;
    }
}
