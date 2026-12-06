using VerticalSlice.Api.Features.FeatureManagement.Services.Models;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

public interface IFeatureRegistry
{
    bool TryGetFeatureKey(Type requestType, out string key);

    IReadOnlyCollection<FeatureInfo> All { get; }
}
