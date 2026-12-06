namespace VerticalSlice.Api.Features.FeatureManagement.Attributes;

/// <summary>
/// Describes a request's feature flag. Without it a routed request is still a feature, keyed
/// <c>Features.{Area}.{Name}</c>, in no group, and created enabled.
/// </summary>
/// <param name="key">The feature's name in the Feature table. Defaults to <c>Features.{Area}.{Name}</c>.</param>
/// <param name="group">The group stored with the feature. Synced at every startup.</param>
/// <param name="enabledByDefault">
/// Whether the feature starts on. Applies only when startup first creates the feature's row; after that the stored
/// state, which admins change, is kept.
/// </param>
/// <param name="description">Stored with the feature and returned by the feature queries. Synced at every startup.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class FeatureMetadataAttribute(
    string? key = null,
    string? group = null,
    bool enabledByDefault = true,
    string? description = null) : Attribute
{
    public string? Key => key;
    public string? Group => group;
    public bool EnabledByDefault => enabledByDefault;
    public string? Description => description;
}
