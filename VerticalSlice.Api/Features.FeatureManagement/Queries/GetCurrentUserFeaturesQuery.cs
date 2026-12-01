using VerticalSlice.Api.Features.FeatureManagement.ViewModels;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

[Authorize]
[Query(
    route: Routes.Features.GetCurrentUser,
    summary: "Get current user's active features.",
    description: "Returns enabled, in-date feature overrides for the logged-in user, grouped by feature name."
)]
public sealed record GetCurrentUserFeaturesQuery : IHttpRequest<IDictionary<string, IEnumerable<FeatureViewModel>>>;

public sealed class GetCurrentUserFeaturesQueryHandler(
        ICurrentUserService currentUserService,
        IRequestPipeline<GetUserFeaturesQuery, ApiResponse<IDictionary<string, IEnumerable<FeatureViewModel>>>> userFeatures
    ) : IHttpRequestHandler<GetCurrentUserFeaturesQuery, IDictionary<string, IEnumerable<FeatureViewModel>>>
{
    public async Task<ApiResponse<IDictionary<string, IEnumerable<FeatureViewModel>>>> HandleAsync(GetCurrentUserFeaturesQuery request, CancellationToken cancellationToken)
    {
        return await userFeatures.SendAsync(new GetUserFeaturesQuery(currentUserService.UserId), cancellationToken);
    }
}
