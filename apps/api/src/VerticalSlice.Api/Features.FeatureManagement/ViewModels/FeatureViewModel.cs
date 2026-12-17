using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.ViewModels;

public sealed partial record FeatureViewModel : IViewModel<FeatureOverride>
{
    public string FeatureId { get; init; } = string.Empty;
    public string FeatureOverrideId { get; init; } = string.Empty;
    [Example("Todos")]
    public string Group { get; set; } = string.Empty;
    [Example("todos.create")]
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    [ValuesOf(typeof(FeatureScope))]
    public string Scope { get; init; } = string.Empty;
    [Example]
    public string? UserId { get; init; }

    // FeatureId, Scope and UserId map by name. See FeatureViewModel.Mapping.cs.
    Mapping<FeatureOverride, FeatureViewModel> Mapping => from => new()
    {
        FeatureOverrideId = StrongIds.Encode(from.Id),
        Group = from.Feature.Group,
        Name = from.Feature.Name,
        Description = from.Feature.Description,
    };
}
