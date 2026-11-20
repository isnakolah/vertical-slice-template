using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api;

public sealed class FeatureGateFilter<TRequest>(
        IFeatureRegistry registry,
        IFeatureEvaluator evaluator,
        ICurrentUserService currentUser
    ) : IEndpointFilter
    where TRequest : notnull
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        // TODO: Check if user is SuperAdmin
        if (!registry.TryGetFeatureKey(typeof(TRequest), out var key))
            throw new InvalidOperationException($"Feature key not found for request type {typeof(TRequest).FullName}");

        var featureIsEnabled = await evaluator
            .IsEnabledAsync(
                key,
                currentUser.OrganizationId, 
                currentUser.UserId, 
                context.HttpContext.RequestAborted);

        if (!featureIsEnabled) 
            throw new UnauthorizedAccessException($"Feature '{key}' is not enabled for the current user or organization.");

        return await next(context);
    }
}
