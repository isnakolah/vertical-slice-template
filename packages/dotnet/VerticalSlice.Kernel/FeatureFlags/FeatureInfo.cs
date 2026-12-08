namespace VerticalSlice.Kernel;

/// <summary>A request's declared feature flag, as the generator lists it from its <see cref="FeatureFlagAttribute"/>.</summary>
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
