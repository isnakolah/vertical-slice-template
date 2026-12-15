using System.Diagnostics.CodeAnalysis;

namespace VerticalSlice.Kernel;

/// <summary>Gives a query its route: GET, 200 with the result.</summary>
/// <remarks>
/// Each <c>{name}</c> in the route is bound to the request's <c>[FromRoute]</c> member of that name. The request's doc comment
/// documents the operation; text in both it and the attribute fails the build (ELG025).
/// </remarks>
[AttributeUsage(AttributeTargets.Class)]
public class QueryAttribute : Attribute
{
    /// <summary>Gets the route template.</summary>
    public string Route { get; }

    /// <summary>Gets the operation's title, or an empty string if it comes from the doc comment.</summary>
    public string Summary { get; }

    /// <summary>Gets the operation's description, or an empty string if it comes from the doc comment.</summary>
    public string Description { get; }

    /// <summary>Gives a query its route.</summary>
    /// <param name="route">The route, such as <c>Routes.Todos.Collection</c>.</param>
    /// <param name="summary">The operation's title, if the request has no doc comment.</param>
    /// <param name="description">The operation's description, if the request has no doc comment.</param>
    public QueryAttribute(
        [StringSyntax(StringSyntaxAttribute.Uri)] string route,
        string summary = "",
        string description = "")
    {
        Route = route;
        Summary = summary;
        Description = description;
    }
}
