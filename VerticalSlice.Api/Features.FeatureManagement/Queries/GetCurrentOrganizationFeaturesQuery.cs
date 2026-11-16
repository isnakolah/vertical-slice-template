using VerticalSlice.Api.DTOs;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

[Authorize]
[Query(
    route: Routes.Features.GetCurrentOrganization,
    summary: "Retrieves all feature flags for the current organization.",
    description: "Fetches the current organization's features grouped by category, showing their enabled states and configuration details. Useful for determining active feature sets in the organization's context."
)]
public sealed record GetCurrentOrganizationFeaturesQuery : IHttpRequest<IDictionary<string, IEnumerable<FeatureGetDTO>>>;

public sealed class GetCurrentOrganizationFeaturesQueryHandler(
        ICurrentUserService currentUserService,
        ISender sender
    ) : IHttpRequestHandler<GetCurrentOrganizationFeaturesQuery, IDictionary<string, IEnumerable<FeatureGetDTO>>>
{
    public async Task<ApiResponse<IDictionary<string, IEnumerable<FeatureGetDTO>>>> Handle(GetCurrentOrganizationFeaturesQuery request, CancellationToken cancellationToken)
    {
        return await sender.Send(new GetOrganizationFeaturesQuery(currentUserService.OrganizationID), cancellationToken);
    }
}
