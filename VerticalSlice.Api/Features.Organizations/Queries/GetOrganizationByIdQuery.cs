using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.Organizations.Queries;

[Authorize]
[Query(Routes.Organizations.GetById,
    summary: "Get organization by ID",
    description: "Retrieves the organization details for the specified ID."
)]
public sealed record GetOrganizationByIdQuery(
        [FromRoute] OrganizationId Id
    ) : IHttpRequest<OrganizationGetDto>;

public sealed class GetOrganizationByIdQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        IMapper mapper
    ) : IHttpRequestHandler<GetOrganizationByIdQuery, OrganizationGetDto>
{
    public async Task<ApiResponse<OrganizationGetDto>> Handle(GetOrganizationByIdQuery request, CancellationToken cancellationToken)
    {
        var organization = await dbContext
            .GetQueryable<Organization>()
            .Where(org => org.Id == request.Id)
            .Where(org => dbContext
                .GetQueryable<OrganizationUser>()
                .Any(member =>
                    member.OrganizationId == org.Id
                    && member.UserId == currentUser.UserId
                    && member.Status == OrganizationUserStatus.Active
                    && !member.IsDeleted))
            .ProjectTo<OrganizationGetDto>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);

        // The same response as an organization that doesn't exist, so outsiders can't tell which IDs are real.
        return organization is null 
            ? ApiResult.NotFound<OrganizationGetDto>("Organization not found") 
            : ApiResult.Ok(organization);
    }
}

public sealed class GetOrganizationByIdQueryValidator : AbstractValidator<GetOrganizationByIdQuery>
{
    public GetOrganizationByIdQueryValidator()
    {
        RuleFor(query => query.Id)
            .NotEmpty()
            .WithMessage("Organization ID cannot be empty.");
    }
}
