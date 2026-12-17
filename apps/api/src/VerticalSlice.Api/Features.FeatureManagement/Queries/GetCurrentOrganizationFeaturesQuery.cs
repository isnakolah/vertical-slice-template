using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
using VerticalSlice.Api.Features.Organizations;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

using GetCurrentOrganizationFeaturesOutcome = Outcome<
    IDictionary<string, IEnumerable<FeatureViewModel>>,
    OrganizationErrors.NotFound>;

/// <summary>Retrieves all feature flags for the current organization.</summary>
/// <remarks>
/// Fetches the current organization's features grouped by category, showing their enabled states and configuration details.
/// Useful for determining active feature sets in the organization's context.
/// </remarks>
[Authorize]
[Query(Routes.Features.CurrentOrganization)]
public sealed record GetCurrentOrganizationFeaturesQuery : IControlPlaneRequest, IHasRequestPromises<GetCurrentOrganizationFeaturesQuery>
{
    public static void Promises(RequestPromises<GetCurrentOrganizationFeaturesQuery> promises) => promises
        .Allows(Audience.SignedIn)
        .Answers();
}

public sealed class GetCurrentOrganizationFeaturesQueryHandler(
        ICurrentUserService currentUserService,
        IRequestPipeline<GetOrganizationFeaturesQuery, GetOrganizationFeaturesQueryOutcome> organizationFeatures
    ) : IRequestHandler<GetCurrentOrganizationFeaturesQuery, GetCurrentOrganizationFeaturesOutcome>
{
    public async Task<GetCurrentOrganizationFeaturesOutcome> HandleAsync(
        GetCurrentOrganizationFeaturesQuery request, CancellationToken cancellationToken)
    {
        (IDictionary<string, IEnumerable<FeatureViewModel>> features, OrganizationErrors.NotFound? error) = await organizationFeatures
            .SendAsync(new GetOrganizationFeaturesQuery(currentUserService.OrganizationId), cancellationToken);

        // The token names an organization that no longer exists or has no members left.
        if (error is OrganizationErrors.NotFound)
            return error;

        return features;
    }
}
