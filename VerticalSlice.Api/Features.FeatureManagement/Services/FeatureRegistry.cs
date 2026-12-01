using VerticalSlice.Api.FeatureFlags.Generated;
using VerticalSlice.Api.Features.FeatureManagement.Services.Models;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

internal sealed class FeatureRegistry : IFeatureRegistry
{
    private readonly IReadOnlyDictionary<Type, FeatureInfo> _map =
        FeatureManifest.Items.ToDictionary(item => item.RequestType);

    public bool TryGetFeatureKey(Type requestType, out string key)
    {
        if (_map.TryGetValue(requestType, out FeatureInfo? info))
        {
            key = info.Key;

            return true;
        }

        key = null!;

        return false;
    }

    public IReadOnlyCollection<FeatureInfo> All => _map.Values.ToArray();
}
