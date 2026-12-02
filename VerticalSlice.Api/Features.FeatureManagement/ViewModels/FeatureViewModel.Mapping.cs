// Written by VerticalSlice.Api.EndpointWriter from FeatureViewModel.cs
// before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
// Projection or From in the view model yourself, and this file leaves that member out.
#nullable enable

using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.ViewModels;

partial record FeatureViewModel
{
    /// <summary>Reads a <see cref="FeatureOverride"/> as this view model in SQL. Nested view models are inlined.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<FeatureOverride, FeatureViewModel>> Projection =
        from => new FeatureViewModel
        {
            FeatureId = (string)from.FeatureId,
            FeatureOverrideId = from.Id,
            Group = from.Feature.Group,
            Name = from.Feature.Name,
            Description = from.Feature.Description,
            Scope = from.Scope.ToString(),
            UserId = from.UserId == null ? null : (string)from.UserId.GetValueOrDefault(),
        };

    /// <summary>Maps a <see cref="FeatureOverride"/> already in memory. Navigations it reads must be loaded.</summary>
    public static FeatureViewModel From(FeatureOverride from) => new()
    {
        FeatureId = (string)from.FeatureId,
        FeatureOverrideId = from.Id,
        Group = from.Feature.Group,
        Name = from.Feature.Name,
        Description = from.Feature.Description,
        Scope = from.Scope.ToString(),
        UserId = from.UserId == null ? null : (string)from.UserId.GetValueOrDefault(),
    };
}

public static class FeatureViewModelMappings
{
    extension(IQueryable<FeatureOverride> query)
    {
        /// <summary>Selects each row as a <see cref="FeatureViewModel"/>, in SQL.</summary>
        public IQueryable<FeatureViewModel> ProjectToFeatureViewModel() => query.Select(FeatureViewModel.Projection);
    }

    extension(FeatureOverride from)
    {
        /// <summary>Maps this <see cref="FeatureOverride"/> to a <see cref="FeatureViewModel"/> in memory.</summary>
        public FeatureViewModel ToFeatureViewModel() => FeatureViewModel.From(from);
    }
}
