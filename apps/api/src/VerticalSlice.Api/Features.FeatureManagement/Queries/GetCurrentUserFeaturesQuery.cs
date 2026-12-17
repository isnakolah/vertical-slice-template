using VerticalSlice.Api.Features.UserManagement;
using VerticalSlice.Api.Features.FeatureManagement.ViewModels;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

using GetCurrentUserFeaturesOutcome = Outcome<
    IDictionary<string, IEnumerable<FeatureViewModel>>,
    CurrentUserErrors.NotFound>;

/// <summary>Get current user's active features.</summary>
/// <remarks>Returns enabled, in-date feature overrides for the logged-in user, grouped by feature name.</remarks>
[Authorize]
[Query(Routes.Features.CurrentUser)]
public sealed record GetCurrentUserFeaturesQuery : IControlPlaneRequest, IHasRequestPromises<GetCurrentUserFeaturesQuery>
{
    public static void Promises(RequestPromises<GetCurrentUserFeaturesQuery> promises) => promises
        .Allows(Audience.SignedIn)
        .Answers();
}

public sealed class GetCurrentUserFeaturesQueryHandler(
        ICurrentUserService currentUserService,
        IRequestPipeline<GetUserFeaturesQuery, GetUserFeaturesQueryOutcome> userFeatures
    ) : IRequestHandler<GetCurrentUserFeaturesQuery, GetCurrentUserFeaturesOutcome>
{
    public async Task<GetCurrentUserFeaturesOutcome> HandleAsync(
        GetCurrentUserFeaturesQuery request, CancellationToken cancellationToken)
    {
        (IDictionary<string, IEnumerable<FeatureViewModel>> features, UserErrors.NotFound? error) = await userFeatures
            .SendAsync(new GetUserFeaturesQuery(currentUserService.UserId), cancellationToken);

        // The token is still valid, but its user was deleted since signing in.
        if (error is UserErrors.NotFound)
            return new CurrentUserErrors.NotFound(currentUserService.UserId.ToString());

        return features;
    }
}
