using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

public interface IFeatureEvaluator
{
    Task<bool> IsEnabledAsync(string featureName, OrganizationId? organizationId, ApplicationUserId? userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Forgets every answer given so far, on every server, so a saved change to a feature or an override applies from the
    /// next request. Call it after the save.
    /// </summary>
    Task InvalidateAsync(CancellationToken cancellationToken);
}
