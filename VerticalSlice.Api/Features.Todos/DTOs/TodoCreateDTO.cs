using VerticalSlice.Api.Features.Todos.Entities.EntityTypeConfigurations;

namespace VerticalSlice.Api.Features.Todos.DTOs;

/// <summary>The body for creating or updating a todo.</summary>
public sealed record TodoCreateDTO : IValidatable
{
    public string Title { get; init; } = "";
    public string? Notes { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(Title).NotEmpty().MaxLength(TodoLimits.TitleMaxLength);
        rules.For(Notes).MaxLength(TodoLimits.NotesMaxLength);
    }
}
