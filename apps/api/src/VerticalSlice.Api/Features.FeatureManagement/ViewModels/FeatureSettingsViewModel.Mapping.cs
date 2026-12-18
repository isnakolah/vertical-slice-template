// Written by VerticalSlice.EndpointWriter from FeatureSettingsViewModel.cs
// before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
// Projection or From in the view model yourself, and this file leaves that member out.
#nullable enable

using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;

namespace VerticalSlice.Api.Features.FeatureManagement.ViewModels;

partial record FeatureSettingsViewModel
{
    /// <summary>Reads a <see cref="Feature"/> as this view model in SQL. Nested view models are inlined.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<Feature, FeatureSettingsViewModel>> Projection =
        from => new FeatureSettingsViewModel
        {
            Id = from.Id,
            Group = from.Group,
            Name = from.Name,
            Description = from.Description,
            Enabled = from.IsEnabled,
            KillSwitch = from.IsKillSwitch,
            Deprecated = from.IsDeprecated,
            OrganizationOverrides = from.FeatureOverrides.Count(featureOverride => featureOverride.Scope == FeatureScope.Organization),
            UserOverrides = from.FeatureOverrides.Count(featureOverride => featureOverride.Scope == FeatureScope.User),
            CreatedAt = from.CreatedOn,
            UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
        };

    /// <summary>Maps a <see cref="Feature"/> already in memory. Navigations it reads must be loaded.</summary>
    public static FeatureSettingsViewModel From(Feature from) => new()
    {
        Id = from.Id,
        Group = from.Group,
        Name = from.Name,
        Description = from.Description,
        Enabled = from.IsEnabled,
        KillSwitch = from.IsKillSwitch,
        Deprecated = from.IsDeprecated,
        OrganizationOverrides = from.FeatureOverrides.Count(featureOverride => featureOverride.Scope == FeatureScope.Organization),
        UserOverrides = from.FeatureOverrides.Count(featureOverride => featureOverride.Scope == FeatureScope.User),
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
    };
}

public static class FeatureSettingsViewModelMappings
{
    extension(IQueryable<Feature> query)
    {
        /// <summary>Selects each row as a <see cref="FeatureSettingsViewModel"/>, in SQL.</summary>
        public IQueryable<FeatureSettingsViewModel> ProjectToFeatureSettingsViewModel() => query.Select(FeatureSettingsViewModel.Projection);
    }

    extension(Feature from)
    {
        /// <summary>Maps this <see cref="Feature"/> to a <see cref="FeatureSettingsViewModel"/> in memory.</summary>
        public FeatureSettingsViewModel ToFeatureSettingsViewModel() => FeatureSettingsViewModel.From(from);
    }
}
