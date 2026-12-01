using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.Organizations.ViewModels;
namespace VerticalSlice.Api.Features.Organizations.Queries;

[Authorize]
[Query(Routes.Organizations.GetById,
    summary: "Get organization by ID",
    description: "Retrieves the organization details for the specified ID."
)]
public sealed record GetOrganizationByIdQuery(
        [FromRoute] OrganizationId Id
    ) : IHttpRequest<OrganizationViewModel>, IValidatable
{
    public void Validate(Rules rules) => rules.For(Id).NotEmpty();
}

public sealed class GetOrganizationByIdQueryHandler(
        IApplicationDbContext dbContext
    ) : IHttpRequestHandler<GetOrganizationByIdQuery, OrganizationViewModel>
{
    public async Task<ApiResponse<OrganizationViewModel>> HandleAsync(GetOrganizationByIdQuery request, CancellationToken cancellationToken)
    {
        var organization = await dbContext
            .GetQueryable<Organization>()
            .Where(organization => organization.Id == request.Id)
            .ProjectToOrganizationViewModel()
            .FirstOrDefaultAsync(cancellationToken);

        return organization is null 
            ? ApiResult.NotFound<OrganizationViewModel>("Organization not found") 
            : ApiResult.Ok(organization);
    }
}
