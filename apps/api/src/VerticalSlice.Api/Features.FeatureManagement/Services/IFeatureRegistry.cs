namespace VerticalSlice.Api.Features.FeatureManagement.Services;

/// <summary>The feature flags the code declares, from the generated manifest.</summary>
public interface IFeatureRegistry
{
    /// <summary>One entry per request with a <c>[FeatureFlag]</c>. Requests sharing a key have an entry each.</summary>
    IReadOnlyCollection<FeatureInfo> All { get; }
}
