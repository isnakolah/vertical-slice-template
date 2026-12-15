namespace VerticalSlice.Kernel;

/// <summary>Binds a settings class to a configuration section, to be injected as <c>IOptions&lt;T&gt;</c>.</summary>
/// <param name="sectionName">The section's name, such as <c>"EmailSettings"</c> or <c>"Auth:Jwt"</c>.</param>
/// <remarks>A setting that's missing keeps the property's initial value.</remarks>
[AttributeUsage(AttributeTargets.Class)]
public sealed class OptionsAttribute(string sectionName) : Attribute
{
    /// <summary>Gets or sets the name of the configuration section.</summary>
    public string SectionName { get; set; } = sectionName;
}
