using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.AspNetCore.Mvc;

using VerticalSlice.Api.Features.Organizations.ViewModels;
namespace VerticalSlice.Api.Features.Organizations.Queries;

using GetOrganizationByIdOutcome = Outcome<
    OrganizationViewModel,
    OrganizationErrors.NotFound,
    RequestErrors.Invalid>;

[Authorize]
[Query(Routes.Organizations.GetById,
    summary: "Get organization by ID",
    description: "Retrieves the organization details for the specified ID."
)]
public sealed record GetOrganizationByIdQuery(
        [FromRoute] OrganizationId Id
    ) : IValidatable
{
    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

public sealed class GetOrganizationByIdQueryHandler(
        IApplicationDbContext dbContext
    ) : IRequestHandler<GetOrganizationByIdQuery, GetOrganizationByIdOutcome>
{
    public async Task<GetOrganizationByIdOutcome> HandleAsync(GetOrganizationByIdQuery request, CancellationToken cancellationToken)
    {
        (OrganizationViewModel organization, OrganizationErrors.NotFound? error) = await dbContext
            .GetQueryable<Organization>()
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
