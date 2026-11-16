using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

[Authorize]
[Query(
    route: Routes.Features.GetCurrentUser,
    summary: "Get current user's active features.",
    description: "Returns enabled, in-date feature overrides for the logged-in user, grouped by feature name."
)]
public sealed record GetCurrentUserFeaturesQuery : IHttpRequest<IDictionary<string, IEnumerable<FeatureGetDTO>>>;

public sealed class GetCurrentUserFeaturesQueryHandler(
        ICurrentUserService currentUserService,
        ISender sender
    ) : IHttpRequestHandler<GetCurrentUserFeaturesQuery, IDictionary<string, IEnumerable<FeatureGetDTO>>>
{
    public async Task<ApiResponse<IDictionary<string, IEnumerable<FeatureGetDTO>>>> Handle(GetCurrentUserFeaturesQuery request, CancellationToken cancellationToken)
    {
        return await sender.Send(new GetUserFeaturesQuery(currentUserService.UserID), cancellationToken);
    }
}
