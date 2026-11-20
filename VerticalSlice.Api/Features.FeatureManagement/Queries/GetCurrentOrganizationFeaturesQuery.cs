using VerticalSlice.Api.DTOs;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

[Authorize]
[Query(
    route: Routes.Features.GetCurrentOrganization,
    summary: "Retrieves all feature flags for the current organization.",
    description: "Fetches the current organization's features grouped by category, showing their enabled states and configuration details. Useful for determining active feature sets in the organization's context."
)]
public sealed record GetCurrentOrganizationFeaturesQuery : IHttpRequest<IDictionary<string, IEnumerable<FeatureGetDto>>>;

public sealed class GetCurrentOrganizationFeaturesQueryHandler(
        ICurrentUserService currentUserService,
        IRequestPipeline<GetOrganizationFeaturesQuery, ApiResponse<IDictionary<string, IEnumerable<FeatureGetDto>>>> organizationFeatures
    ) : IHttpRequestHandler<GetCurrentOrganizationFeaturesQuery, IDictionary<string, IEnumerable<FeatureGetDto>>>
{
    public async Task<ApiResponse<IDictionary<string, IEnumerable<FeatureGetDto>>>> Handle(GetCurrentOrganizationFeaturesQuery request, CancellationToken cancellationToken)
    {
        return await organizationFeatures.Send(new GetOrganizationFeaturesQuery(currentUserService.OrganizationId), cancellationToken);
    }
}
