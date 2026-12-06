using System.Diagnostics.CodeAnalysis;

namespace VerticalSlice.Kernel;

/// <summary>
/// Gives a command its route. Which attribute it is decides the method and what a success sends: the endpoint writer
/// reads it, together with the handler's <c>Outcome&lt;T, ...&gt;</c>, and a handler only ever returns a value.
/// <list type="table">
/// <item><term><see cref="CreateCommandAttribute"/></term><description>POST, 201 with <c>Location</c> and the new resource.</description></item>
/// <item><term><see cref="ActionCommandAttribute"/></term><description>POST, 200 with the result (an action or transition, such as <c>complete</c>).</description></item>
/// <item><term><see cref="UpdateCommandAttribute"/></term><description>PUT, 200 with the updated resource.</description></item>
/// <item><term><see cref="PatchCommandAttribute"/></term><description>PATCH (JSON Merge Patch), 200 with the updated resource.</description></item>
/// <item><term><see cref="DeleteCommandAttribute"/></term><description>DELETE, 204.</description></item>
/// </list>
/// Whatever the attribute, a handler whose success value is <see cref="Done"/> is answered with 204 No Content.
/// </summary>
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

    public string Route { get; }
    public CommandType Type { get; }

    /// <summary>
    /// Summary documentation for this command.
    /// </summary>
    public string Summary { get; }

    /// <summary>
    /// Detailed description for this command.
    /// </summary>
    public string Description { get; }
}

/// <summary>
/// POST that creates a resource: 201, the resource as the body, and its URL in <c>Location</c>.
/// </summary>
/// <param name="location">
/// The new resource's route, such as <c>Routes.Todos.Item</c>. Each <c>{name}</c> in it is filled from the property of
/// the same name on the handler's success value (<c>{id}</c> from <c>Id</c>), checked by the compiler.
/// </param>
public sealed class CreateCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary,
    string description,
    [StringSyntax(StringSyntaxAttribute.Uri)] string location)
    : CommandAttribute(route, CommandType.Post, summary, description)
{
    public string Location { get; } = location;
}

/// <summary>
/// POST that performs an action or a state transition on a resource, such as <c>POST /todos/{id}/complete</c>, or a
/// procedure such as signing in: 200 with the result. Repeating an action whose target state already holds succeeds.
/// </summary>
public sealed class ActionCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary,
    string description)
    : CommandAttribute(route, CommandType.Post, summary, description);

/// <summary>PUT that replaces a resource, or sets a sub-resource to an explicit state: 200 with the result.</summary>
public sealed class UpdateCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary,
    string description)
    : CommandAttribute(route, CommandType.Put, summary, description);

/// <summary>
/// PATCH with a JSON Merge Patch body (RFC 7396): only the members sent change, <c>null</c> clears one. Model each
/// member as <see cref="Optional{T}"/> so absent and null can be told apart. 200 with the updated resource.
/// </summary>
public sealed class PatchCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary,
    string description)
    : CommandAttribute(route, CommandType.Patch, summary, description);

/// <summary>DELETE: 204 once the resource is gone, 404 when there was nothing to delete.</summary>
public sealed class DeleteCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary,
    string description)
    : CommandAttribute(route, CommandType.Delete, summary, description);

public enum CommandType
{
    Post,
    Put,
    Patch,
    Delete
}
