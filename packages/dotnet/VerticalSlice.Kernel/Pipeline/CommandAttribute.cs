using System.Diagnostics.CodeAnalysis;

namespace VerticalSlice.Kernel;

/// <summary>Gives a command its route, HTTP method and success response.</summary>
/// <remarks>
/// <list type="table">
/// <item><term><see cref="CreateCommandAttribute"/></term><description>POST, 201 with <c>Location</c> and the new resource.</description></item>
/// <item><term><see cref="ActionCommandAttribute"/></term><description>POST, 200 with the result (an action or transition, such as <c>complete</c>).</description></item>
/// <item><term><see cref="UpdateCommandAttribute"/></term><description>PUT, 200 with the updated resource.</description></item>
/// <item><term><see cref="PatchCommandAttribute"/></term><description>PATCH (JSON Merge Patch), 200 with the updated resource.</description></item>
/// <item><term><see cref="DeleteCommandAttribute"/></term><description>DELETE, 204.</description></item>
/// </list>
/// Whatever the attribute, a handler whose success value is <see cref="Done"/> is answered with 204 No Content.
/// <para>Each <c>{name}</c> in a route is bound to the request's <c>[FromRoute]</c> member of that name.</para>
/// <para>The request's doc comment documents the operation. Text in both it and the attribute fails the build (ELG025).</para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class)]
public abstract class CommandAttribute : Attribute
{
    internal CommandAttribute(
        [StringSyntax(StringSyntaxAttribute.Uri)] string route,
        CommandType type,
        string summary,
        string description)
    {
        Route = route;
        Type = type;
        Summary = summary;
        Description = description;
    }

    /// <summary>Gets the route template.</summary>
    public string Route { get; }

    /// <summary>Gets the HTTP method.</summary>
    public CommandType Type { get; }

    /// <summary>Gets the operation's title, or an empty string if it comes from the doc comment.</summary>
    public string Summary { get; }

    /// <summary>Gets the operation's description, or an empty string if it comes from the doc comment.</summary>
    public string Description { get; }
}

/// <summary>
/// POST that creates a resource: 201, the resource as the body, and its URL in <c>Location</c>.
/// </summary>
/// <param name="route">The route, such as <c>Routes.Todos.Collection</c>.</param>
/// <param name="location">The new resource's route, such as <c>Routes.Todos.Item</c>, filled from the success value.</param>
/// <param name="summary">The operation's title, if the request has no doc comment.</param>
/// <param name="description">The operation's description, if the request has no doc comment.</param>
public sealed class CreateCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    [StringSyntax(StringSyntaxAttribute.Uri)] string location,
    string summary = "",
    string description = "")
    : CommandAttribute(route, CommandType.Post, summary, description)
{
    /// <summary>Gets the new resource's route template.</summary>
    public string Location { get; } = location;
}

/// <summary>
/// POST that performs an action or a state transition on a resource, such as <c>POST /todos/{id}/complete</c>, or a
/// procedure such as signing in: 200 with the result. Repeating an action whose target state already holds succeeds.
/// </summary>
/// <param name="route">The route, such as <c>Routes.Todos.Complete</c>.</param>
/// <param name="summary">The operation's title, if the request has no doc comment.</param>
/// <param name="description">The operation's description, if the request has no doc comment.</param>
public sealed class ActionCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary = "",
    string description = "")
    : CommandAttribute(route, CommandType.Post, summary, description);

/// <summary>PUT that replaces a resource, or sets a sub-resource to an explicit state: 200 with the result.</summary>
/// <param name="route">The route, such as <c>Routes.Todos.Item</c>.</param>
/// <param name="summary">The operation's title, if the request has no doc comment.</param>
/// <param name="description">The operation's description, if the request has no doc comment.</param>
public sealed class UpdateCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary = "",
    string description = "")
    : CommandAttribute(route, CommandType.Put, summary, description);

/// <summary>
/// PATCH with a JSON Merge Patch body (RFC 7396): only the members sent change, <c>null</c> clears one. Model each
/// member as <see cref="Optional{T}"/> so absent and null can be told apart. 200 with the updated resource.
/// </summary>
/// <param name="route">The route, such as <c>Routes.Todos.Item</c>.</param>
/// <param name="summary">The operation's title, if the request has no doc comment.</param>
/// <param name="description">The operation's description, if the request has no doc comment.</param>
public sealed class PatchCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary = "",
    string description = "")
    : CommandAttribute(route, CommandType.Patch, summary, description);

/// <summary>DELETE: 204 once the resource is gone, 404 when there was nothing to delete.</summary>
/// <param name="route">The route, such as <c>Routes.Todos.Item</c>.</param>
/// <param name="summary">The operation's title, if the request has no doc comment.</param>
/// <param name="description">The operation's description, if the request has no doc comment.</param>
public sealed class DeleteCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary = "",
    string description = "")
    : CommandAttribute(route, CommandType.Delete, summary, description);

/// <summary>The HTTP method a command is sent with.</summary>
public enum CommandType
{
    /// <summary>A create (<see cref="CreateCommandAttribute"/>) or an action (<see cref="ActionCommandAttribute"/>).</summary>
    Post,

    /// <summary>A replacement: <see cref="UpdateCommandAttribute"/>.</summary>
    Put,

    /// <summary>A change to some members: <see cref="PatchCommandAttribute"/>.</summary>
    Patch,

    /// <summary>A delete: <see cref="DeleteCommandAttribute"/>.</summary>
    Delete
}
