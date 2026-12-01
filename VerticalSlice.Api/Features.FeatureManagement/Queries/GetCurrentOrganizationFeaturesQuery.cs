using VerticalSlice.Api.Features.FeatureManagement.ViewModels;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

[Authorize]
[Query(
    route: Routes.Features.GetCurrentOrganization,
    summary: "Retrieves all feature flags for the current organization.",
    description: "Fetches the current organization's features grouped by category, showing their enabled states and configuration details. Useful for determining active feature sets in the organization's context."
)]
public sealed record GetCurrentOrganizationFeaturesQuery : IHttpRequest<IDictionary<string, IEnumerable<FeatureViewModel>>>;

public sealed class GetCurrentOrganizationFeaturesQueryHandler(
        ICurrentUserService currentUserService,
        IRequestPipeline<GetOrganizationFeaturesQuery, ApiResponse<IDictionary<string, IEnumerable<FeatureViewModel>>>> organizationFeatures
    ) : IHttpRequestHandler<GetCurrentOrganizationFeaturesQuery, IDictionary<string, IEnumerable<FeatureViewModel>>>
{
    public async Task<ApiResponse<IDictionary<string, IEnumerable<FeatureViewModel>>>> HandleAsync(GetCurrentOrganizationFeaturesQuery request, CancellationToken cancellationToken)
    {
        return await organizationFeatures.SendAsync(new GetOrganizationFeaturesQuery(currentUserService.OrganizationId), cancellationToken);
    }
}
