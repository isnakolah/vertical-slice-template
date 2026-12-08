using VerticalSlice.Api.FeatureFlags.Generated;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

internal sealed class FeatureRegistry : IFeatureRegistry
{
    public IReadOnlyCollection<FeatureInfo> All { get; } = FeatureManifest.Items;
}
