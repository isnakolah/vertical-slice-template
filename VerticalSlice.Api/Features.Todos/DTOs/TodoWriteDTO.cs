using VerticalSlice.Api.Features.Todos.Entities.EntityTypeConfigurations;

namespace VerticalSlice.Api.Features.Todos.DTOs;

/// <summary>The body for creating or updating a todo.</summary>
public sealed record TodoWriteDTO
{
    public string Title { get; init; } = "";
    public string? Notes { get; init; }
}

public sealed class TodoWriteDTOValidator : AbstractValidator<TodoWriteDTO>
{
    public TodoWriteDTOValidator()
    {
        RuleFor(dto => dto.Title)
            .NotEmpty()
            .MaximumLength(TodoLimits.TitleMaxLength);

        RuleFor(dto => dto.Notes)
            .MaximumLength(TodoLimits.NotesMaxLength);
    }
}
