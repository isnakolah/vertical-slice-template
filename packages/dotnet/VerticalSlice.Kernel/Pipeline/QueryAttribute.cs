using System.Diagnostics.CodeAnalysis;

namespace VerticalSlice.Kernel;

[AttributeUsage(AttributeTargets.Class)]
public class QueryAttribute : Attribute
{
    public string Route { get; }
    public string Summary { get; }
    public string Description { get; }

    public QueryAttribute(
        [StringSyntax(StringSyntaxAttribute.Uri)] string route,
        string summary,
        string description)
    {
        Route = route;
        Summary = summary;
        Description = description;
    }
}
