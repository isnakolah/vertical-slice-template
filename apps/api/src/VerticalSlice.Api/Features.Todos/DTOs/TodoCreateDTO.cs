using VerticalSlice.Api.Features.Todos.Entities.EntityTypeConfigurations;

namespace VerticalSlice.Api.Features.Todos.DTOs;

/// <summary>The body for creating a todo, or replacing one with PUT.</summary>
public sealed record TodoCreateDTO : IValidatable
{
    [Example("Write the API contract")]
    public string Title { get; init; } = "";
    [Example("One page, with examples.")]
    public string? Notes { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(Title).NotEmpty().MaxLength(TodoLimits.TitleMaxLength);
        rules.For(Notes).MaxLength(TodoLimits.NotesMaxLength);
    }
}

/// <summary>
/// The JSON Merge Patch body for a todo: only the members sent change. <c>"notes": null</c> clears the notes; a title
/// can be changed but not cleared.
/// </summary>
public sealed record TodoPatchDTO : IValidatable
{
    [Example("Write the API contract")]
    public Optional<string> Title { get; init; }
    [Example("One page, with examples.")]
    public Optional<string?> Notes { get; init; }

    public void Validate(Rules rules)
    {
        if (Title.IsSet)
            rules.For(Title.Value, path: nameof(Title)).NotEmpty().MaxLength(TodoLimits.TitleMaxLength);

        if (Notes.IsSet)
            rules.For(Notes.Value, path: nameof(Notes)).MaxLength(TodoLimits.NotesMaxLength);
    }
}
