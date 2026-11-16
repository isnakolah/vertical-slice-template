using VerticalSlice.Api.Features.FeatureManagement.Services;
using MediatR.Pipeline;

namespace VerticalSlice.Api;

public sealed class FeatureGateBehavior<TRequest>(
        IFeatureRegistry registry,
        IFeatureEvaluator evaluator,
        ICurrentUserService currentUser
    ) : IRequestPreProcessor<TRequest>
    where TRequest : notnull
{
    public async Task Process(TRequest request, CancellationToken cancellationToken)
    {
        // TODO: Check if user is SuperAdmin
        if (!registry.TryGetFeatureKey(typeof(TRequest), out var key))
            throw new InvalidOperationException($"Feature key not found for request type {typeof(TRequest).FullName}");

        var featureIsEnabled = await evaluator
            .IsEnabledAsync(
                key,
                currentUser.OrganizationID, 
                currentUser.UserID, 
                cancellationToken);

        if (!featureIsEnabled) 
            throw new UnauthorizedAccessException($"Feature '{key}' is not enabled for the current user or organization.");
    }
}