using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.Extensions.Caching.Distributed;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

public interface IFeatureEvaluator
{
    Task<bool> IsEnabledAsync(string featureName, OrganizationId? organizationId, ApplicationUserId? userId, CancellationToken cancellationToken = default);

    static Task BumpAsync(IDistributedCache dist, CancellationToken cancellationToken = default)
        => dist.SetAsync("features:v", BitConverter.GetBytes(Random.Shared.Next()), new DistributedCacheEntryOptions(), cancellationToken);
}