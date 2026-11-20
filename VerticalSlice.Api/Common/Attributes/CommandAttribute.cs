using System.Diagnostics.CodeAnalysis;

namespace VerticalSlice.Api;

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

public sealed class CreateCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary,
    string description)
    : CommandAttribute(route, CommandType.Post, summary, description);

public sealed class UpdateCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary,
    string description)
    : CommandAttribute(route, CommandType.Put, summary, description);

public sealed class DeleteCommandAttribute(
    [StringSyntax(StringSyntaxAttribute.Uri)] string route,
    string summary,
    string description)
    : CommandAttribute(route, CommandType.Delete, summary, description);

public enum CommandType
{
    Post,
    Put,
    Delete
}
