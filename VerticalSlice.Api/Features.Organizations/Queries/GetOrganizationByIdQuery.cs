using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Organizations.Queries;

[Authorize]
[Query(Routes.Organizations.GetById,
    summary: "Get organization by ID",
    description: "Retrieves the organization details for the specified ID."
)]
public sealed record GetOrganizationByIdQuery(
        [FromRoute] OrganizationID ID
    ) : IHttpRequest<OrganizationGetDTO>;

public sealed class GetOrganizationByIdQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IMapper mapper
    ) : IHttpRequestHandler<GetOrganizationByIdQuery, OrganizationGetDTO>
{
    public async Task<ApiResponse<OrganizationGetDTO>> Handle(GetOrganizationByIdQuery request, CancellationToken cancellationToken)
    {
        var organization = await dbContext
            .GetQueryable<Organization>()
            .Where(org => org.ID == request.ID)
            .Where(org => dbContext.OrganizationsOf(currentUser.UserID).Contains(org.ID))
            .ProjectTo<OrganizationGetDTO>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);

        // The same response as an organization that doesn't exist, so outsiders can't tell which IDs are real.
        if (organization is null)
            return ApiResult.NotFound<OrganizationGetDTO>("Organization not found");

        return ApiResult.Ok(organization);
    }
}

public sealed class GetOrganizationByIdQueryValidator : AbstractValidator<GetOrganizationByIdQuery>
{
    public GetOrganizationByIdQueryValidator()
    {
        RuleFor(query => query.ID)
            .NotEmpty()
            .WithMessage("Organization ID cannot be empty.");
    }
}
