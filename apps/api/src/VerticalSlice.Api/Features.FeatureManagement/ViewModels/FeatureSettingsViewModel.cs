using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;

namespace VerticalSlice.Api.Features.FeatureManagement.ViewModels;

/// <summary>A feature's settings as a system admin sees them: its global state, its kill switch and how many overrides it has.</summary>
public sealed partial record FeatureSettingsViewModel : IViewModel<Feature>
{
    public FeatureId Id { get; init; }
    [Example("Todos")]
    public string Group { get; init; } = string.Empty;
    [Example("todos.create")]
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    /// <summary>Whether it's on for everyone without an override of their own.</summary>
    public bool Enabled { get; init; }
    /// <summary>Whether its kill switch is active: it's off for everyone, whatever any override says.</summary>
    public bool KillSwitch { get; init; }
    /// <summary>Whether no request declares its key any more.</summary>
    public bool Deprecated { get; init; }
    [Example(3)]
    public int OrganizationOverrides { get; init; }
    [Example(12)]
    public int UserOverrides { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>When it last changed: when it was created, until its first change.</summary>
    public DateTime UpdatedAt { get; init; }

    // Id, Group, Name and Description map by name. See FeatureSettingsViewModel.Mapping.cs.
    Mapping<Feature, FeatureSettingsViewModel> Mapping => from => new()
    {
        Enabled = from.IsEnabled,
        KillSwitch = from.IsKillSwitch,
        Deprecated = from.IsDeprecated,
        OrganizationOverrides = from.FeatureOverrides.Count(featureOverride => featureOverride.Scope == FeatureScope.Organization),
        UserOverrides = from.FeatureOverrides.Count(featureOverride => featureOverride.Scope == FeatureScope.User),
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
    };
}
