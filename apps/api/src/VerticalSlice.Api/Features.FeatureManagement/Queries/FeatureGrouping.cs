using VerticalSlice.Api.Features.FeatureManagement.ViewModels;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

/// <summary>How the feature queries group what they return.</summary>
internal static class FeatureGrouping
{
    extension(IEnumerable<FeatureViewModel> features)
    {
        /// <summary>
        /// Groups features by area: the group their <c>[FeatureFlag]</c> declares, or else the area in their key. A key
        /// from before keys were declared, <c>Features.Todos.TodoCreate</c>, is in <c>Todos</c>; a declared key such as
        /// <c>Todos.Create</c> is in its first segment, <c>Todos</c>.
        /// </summary>
        public IDictionary<string, IEnumerable<FeatureViewModel>> GroupByArea() =>
            features
                .Select(feature => feature with { Group = AreaOf(feature) })
                .GroupBy(feature => feature.Group)
                .ToDictionary(group => group.Key, group => (IEnumerable<FeatureViewModel>)group.ToArray());
    }

    private static string AreaOf(FeatureViewModel feature)
    {
        if (!string.IsNullOrEmpty(feature.Group))
            return feature.Group;

        string[] segments = feature.Name.Split('.');

        return segments is ["Features", { } area, _, ..] ? area : segments[0];
    }
}
