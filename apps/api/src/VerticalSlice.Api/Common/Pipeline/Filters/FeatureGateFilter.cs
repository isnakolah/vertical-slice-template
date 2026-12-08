using System.Reflection;
using VerticalSlice.Api.Features.FeatureManagement;
using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api;

/// <summary>
/// Answers <see cref="FeatureErrors.Disabled"/> for a request whose feature flag is off for the caller. Wraps only
/// requests with a <see cref="FeatureFlagAttribute"/>; the rest, control-plane requests among them, are never gated.
/// System admins are gated like everyone else, so a kill switch stops a feature for everyone.
/// </summary>
/// <remarks>
/// Decides from this server's in-memory snapshot, so it does no I/O and can't fail because the database can't be reached.
/// </remarks>
[AppliesWhenAttributed(typeof(FeatureFlagAttribute))]
[FailsWith(typeof(FeatureErrors.Disabled))]
public sealed class FeatureGateFilter<TRequest>(
        IFeatureSnapshot flags,
        ICurrentUserService currentUser,
        IDateTimeService clock
    ) : IEndpointFilter
    where TRequest : notnull
{
    // Read once per request type. The attribute isn't inherited, as the generator's check isn't either.
    private static readonly FeatureFlagAttribute? Flag = typeof(TRequest).GetCustomAttribute<FeatureFlagAttribute>(inherit: false);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        // The endpoint writer adds this filter only to requests with the attribute.
        if (Flag is null)
            throw new System.Diagnostics.UnreachableException($"{typeof(TRequest).FullName} is gated but has no [FeatureFlag]");

        FeatureDecision decision = FeatureRules.Decide(
            flags.Current,
            Flag.Key,
            Flag.EnabledByDefault,
            currentUser.OrganizationId,
            currentUser.UserId,
            clock.UtcNow);

        return decision.Enabled
            ? await next(context)
            : new FeatureErrors.Disabled(Flag.Key).ToProblem();
    }
}
