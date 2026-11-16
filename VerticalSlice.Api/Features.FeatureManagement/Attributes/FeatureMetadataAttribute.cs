namespace VerticalSlice.Api.Features.FeatureManagement.Attributes;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class FeatureMetadataAttribute(
    string? key = null,
    string? group = null,
    bool enabledByDefault = false,
    string? description = null) : Attribute
{
    public string? Key => key;
    public string? Group => group;
    public bool EnabledByDefault => enabledByDefault;
    public string? Description => description;
}