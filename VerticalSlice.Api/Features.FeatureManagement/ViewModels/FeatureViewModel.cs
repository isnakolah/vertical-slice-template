using VerticalSlice.Api.Features.FeatureManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.ViewModels;

public sealed partial record FeatureViewModel : IViewModel<FeatureOverride>
{
    public string FeatureId { get; init; } = string.Empty;
    public string FeatureOverrideId { get; init; } = string.Empty;
    public string Group { get; set; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string Scope { get; init; } = string.Empty;
    public string? UserId { get; init; }

    // FeatureId, Scope and UserId map by name. See FeatureViewModel.Mapping.cs.
    Mapping<FeatureOverride, FeatureViewModel> Mapping => from => new()
    {
        FeatureOverrideId = from.Id,
        Group = from.Feature.Group,
        Name = from.Feature.Name,
        Description = from.Feature.Description,
    };
}
