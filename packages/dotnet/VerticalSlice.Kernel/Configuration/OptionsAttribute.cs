namespace VerticalSlice.Kernel;

[AttributeUsage(AttributeTargets.Class)]
public sealed class OptionsAttribute(string sectionName) : Attribute
{
    public string SectionName { get; set; } = sectionName;
}