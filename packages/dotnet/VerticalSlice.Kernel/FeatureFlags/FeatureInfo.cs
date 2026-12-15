namespace VerticalSlice.Kernel;

/// <summary>A request's declared feature flag, as the generator lists it from its <see cref="FeatureFlagAttribute"/>.</summary>
/// <param name="RequestType">The request the attribute is on. Several may share a key.</param>
/// <param name="Key">The flag's name in the Feature table, such as <c>Todos.Create</c>.</param>
/// <param name="Kind">What the flag is for, which decides its default.</param>
/// <param name="Group">The group stored with the feature, or null for none.</param>
/// <param name="Description">What the feature queries say about it, or null for nothing.</param>
public sealed record FeatureInfo(
    Type RequestType,
    string Key,
    FeatureKind Kind,
    string? Group,
    string? Description = null
)
{
    /// <inheritdoc cref="FeatureFlagAttribute.EnabledByDefault"/>
    public bool EnabledByDefault => Kind.EnabledByDefault();
}
