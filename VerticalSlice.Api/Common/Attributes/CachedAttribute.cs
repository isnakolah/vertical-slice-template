namespace VerticalSlice.Api;

[AttributeUsage(AttributeTargets.Class)]
public sealed class CachedAttribute(Type keyBuilderType) : Attribute
{
    public Type KeyBuilderType { get; } = keyBuilderType ?? throw new ArgumentNullException(nameof(keyBuilderType));
}