using VerticalSlice.Api.Features.FeatureManagement.ViewModels;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

/// <summary>How the feature queries group what they return.</summary>
internal static class FeatureGrouping
{
    extension(IEnumerable<FeatureViewModel> features)
    {
        /// <summary>
        /// Groups features by the area in their key, the segment after the first: <c>Features.Todos.TodoCreate</c> is in
        /// <c>Todos</c>. A key without one, which a <c>[FeatureMetadata]</c> key can be, keeps its stored group.
        /// </summary>
        public IDictionary<string, IEnumerable<FeatureViewModel>> GroupByArea() =>
            features
                .Select(feature => feature with { Group = AreaOf(feature) })
                .GroupBy(feature => feature.Group)
                .ToDictionary(group => group.Key, group => (IEnumerable<FeatureViewModel>)group.ToArray());
    }

    private static string AreaOf(FeatureViewModel feature)
    {
        string[] segments = feature.Name.Split('.');

        return segments.Length > 1 ? segments[1] : feature.Group;
    }
}
