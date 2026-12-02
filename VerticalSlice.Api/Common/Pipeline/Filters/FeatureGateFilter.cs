using VerticalSlice.Api.Features.FeatureManagement;
using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api;

/// <summary>
/// Answers <see cref="FeatureErrors.Disabled"/> for a request whose feature is switched off for the caller. System admins
/// are gated like everyone else, so a kill switch stops a feature for everyone; only an <see cref="IUngatedRequest"/>
/// isn't gated.
/// </summary>
[SkipsWhenImplemented(typeof(IUngatedRequest))]
[FailsWith(typeof(FeatureErrors.Disabled))]
public sealed class FeatureGateFilter<TRequest>(
        IFeatureRegistry registry,
        IFeatureEvaluator evaluator,
        ICurrentUserService currentUser
    ) : IEndpointFilter
    where TRequest : notnull
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        // The registry is built from every routed request at startup, so a request without a key is a bug in it.
        if (!registry.TryGetFeatureKey(typeof(TRequest), out string? key))
            throw new System.Diagnostics.UnreachableException($"Feature key not found for request type {typeof(TRequest).FullName}");

        bool featureIsEnabled = await evaluator
            .IsEnabledAsync(
                key,
                currentUser.OrganizationId,
                currentUser.UserId,
                context.HttpContext.RequestAborted);

        return featureIsEnabled
            ? await next(context)
            : new FeatureErrors.Disabled(key).ToProblem();
    }
}

/// <summary>
/// A request the feature gate never closes: the kill switch itself. Gated like the rest, switching it off would leave no
/// way to switch anything back on.
/// </summary>
public interface IUngatedRequest;
